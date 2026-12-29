using System.Numerics;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Words;
using Rusty.Engine.Testing;
using RustyWorlds.Flying;
using RustyWorlds.Land;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Island;

/// <summary>What grows where on an island, and what it is to walk there.</summary>
public sealed class PlantsTests
{
    private const float Step = 1f / 60;

    private static readonly Lazy<IslandLand[]> Islands = new(() => [.. new ulong[] { 1, 27, 38 }.Select(seed => KeptIslands.Land(seed))]);

    /// <summary>Squares of the land 48 m wide, each with its middle's kind of country and everything that grows on it.</summary>
    private static IEnumerable<(IslandLand Land, Biome Country, List<Plant> Plants)> Squares()
    {
        foreach (IslandLand land in Islands.Value)
            for (int node = 0; node < land.Grid.Count; node += 7)
            {
                (double x, double z) = (land.Grid.X(node), land.Grid.Z(node));
                if (land.Depth(x, z) > 0) continue;
                Ground ground = land.Map.At(x, z);
                yield return (land, Biomes.Of(ground.Temperature, ground.Moisture, ground.Rock, new()), land.Plants.In(x - 24, z - 24, 48));
            }
    }

    [Fact]
    public void Woods_grow_in_damp_country_single_trees_on_grassland_shrubs_where_it_is_dry_and_nothing_in_the_desert()
    {
        ILookup<Biome, List<Plant>> squares = Squares().ToLookup(square => square.Country, square => square.Plants);
        foreach (Biome wood in new[] { Biome.TemperateForest, Biome.BorealForest, Biome.Rainforest })
        {
            Assert.InRange(squares[wood].Average(Trees), 20, 52);
            // There are clearings and there is thick wood.
            Assert.Contains(squares[wood], plants => Trees(plants) < 8);
            Assert.Contains(squares[wood], plants => Trees(plants) > 35);
        }
        Assert.InRange(squares[Biome.Grassland].Average(Trees), .3, 6);
        Assert.InRange(squares[Biome.Shrubland].Average(Trees), 0, 3);
        Assert.InRange(squares[Biome.Shrubland].Average(Shrubs), 20, 50);
        // Cold woods are of pines, and wet hot ones of oaks.
        Assert.True(Share(Biome.BorealForest, PlantKind.Pine) > .7);
        Assert.True(Share(Biome.Rainforest, PlantKind.Oak) > .8);

        static int Trees(List<Plant> plants) => plants.Count(plant => plant.Kind != PlantKind.Shrub);
        static int Shrubs(List<Plant> plants) => plants.Count(plant => plant.Kind == PlantKind.Shrub);
        double Share(Biome country, PlantKind kind) => (double)squares[country].Sum(plants => plants.Count(plant => plant.Kind == kind)) / squares[country].Sum(Trees);
    }

    [Fact]
    public void Nothing_grows_in_water_on_the_beach_on_bare_rock_or_on_a_cliff_and_all_of_it_stands_on_the_ground()
    {
        int seen = 0;
        foreach ((IslandLand land, _, List<Plant> plants) in Squares())
            foreach (Plant plant in plants)
            {
                seen++;
                (double x, double z) = (plant.Foot.X, plant.Foot.Z);
                Assert.True(land.Depth(x, z) < -.3, $"{plant} stands in water.");
                Assert.NotEqual("on the beach", land.Country(x, z));
                Assert.NotEqual("on bare rock", land.Country(x, z));
                Assert.Equal(land.Height(x, z), plant.Foot.Y, .01);
                Assert.InRange(Math.Abs(land.Height(x + .5, z) - land.Height(x - .5, z)), 0, .8);
                Assert.InRange(Math.Abs(land.Height(x, z + .5) - land.Height(x, z - .5)), 0, .8);
            }
        Assert.True(seen > 10_000);
    }

    /// <summary>
    /// Along a border the one country goes over into the other, but nothing strays to where it doesn't grow at all: no tuft of grass
    /// into the desert or onto ice, and no tree onto the tundra. No island has much ice or tundra, so their climates are asked for.
    /// </summary>
    [Fact]
    public void Desert_and_ice_are_bare_up_to_their_borders_and_no_tree_strays_onto_the_tundra()
    {
        const double close = .004;
        (int mixed, BiomeSettings at) = (0, new());
        for (long row = 0; row < 60; row++)
            for (long column = 0; column < 60; column++)
            {
                Assert.Equal((0, 0, 0, 0), All(.7, at.Desert - close));
                Assert.Equal((0, 0, 0, 0), All(at.Ice - close, .5));
                Assert.Equal((0, 0), (All(at.Tundra - close, .6).Trees, All(at.Tundra - close, .6).Alone));
                if (All(.7, at.Desert + close).Grass == 0) mixed++;

                (double Trees, double Alone, double Shrubs, double Grass) All(double temperature, double moisture)
                {
                    IslandPlants.Growth growth = IslandPlants.At(temperature, moisture, 77, column, row);
                    return (growth.Trees, growth.Alone, growth.Shrubs, growth.Grass);
                }
            }
        // On this side of the border it thins out.
        Assert.InRange(mixed, 900, 2000);

        // And so it is on an island, along every border of its deserts.
        int bare = 0;
        foreach (IslandLand land in Islands.Value)
            for (int node = 0; node + 1 < land.Grid.Count; node++)
            {
                if (land.Grid.IsEdge(node) || Desert(land, land.Grid.X(node), land.Grid.Z(node)) == Desert(land, land.Grid.X(node + 1), land.Grid.Z(node))) continue;
                for (double x = land.Grid.X(node); x < land.Grid.X(node + 1); x++)
                {
                    if (!Desert(land, x, land.Grid.Z(node))) continue;
                    bare++;
                    Assert.Equal(0, land.Plants.Grass(x, land.Grid.Z(node)).Close);
                }
                Assert.DoesNotContain(land.Plants.In(land.Grid.X(node), land.Grid.Z(node) - 8, 32), plant => Desert(land, plant.Foot.X, plant.Foot.Z));
            }
        Assert.True(bare > 5000, $"{bare}");

        static bool Desert(IslandLand land, double x, double z)
        {
            Ground ground = land.Map.At(x, z);
            return Biomes.Of(ground.Temperature, ground.Moisture, 0, new()) == Biome.Desert;
        }
    }

    /// <summary>No island is cold enough for much of it, so the rule itself is asked.</summary>
    [Fact]
    public void Where_it_is_very_cold_only_low_shrubs_grow_and_on_ice_nothing()
    {
        foreach (Biome country in new[] { Biome.Tundra, Biome.IceField, Biome.Alpine, Biome.Desert, Biome.Sea })
        {
            IslandPlants.Growth growth = IslandPlants.In(country);
            Assert.Equal((0, 0), (growth.Trees, growth.Alone));
            Assert.Equal(country == Biome.Tundra, growth.Shrubs > 0);
        }
        Assert.True(IslandPlants.In(Biome.Tundra).Tall < .5f);
    }

    /// <summary>Whether they are asked for in large squares or in small ones, from one thread or from many.</summary>
    [Fact]
    public void The_same_number_has_the_same_woods_and_another_has_others()
    {
        IslandLand first = Islands.Value[0], again = IslandLand.Make(1), other = Islands.Value[1];
        const double from = -2048, wide = 1024, piece = 128;
        List<Plant> all = first.Plants.In(from, from, wide);
        Assert.True(all.Count > 5000);
        Assert.Equal(all.Count, all.Select(plant => plant.Spot).Distinct().Count());
        Plant[] pieces = [.. Enumerable.Range(0, 64).AsParallel().SelectMany(i => again.Plants.In(from + i % 8 * piece, from + i / 8 * piece, piece))];
        Assert.Equal(all.OrderBy(plant => plant.Spot), pieces.OrderBy(plant => plant.Spot));
        Assert.NotEqual(all.Select(plant => plant.Foot), other.Plants.In(from, from, wide).Select(plant => plant.Foot));
    }

    [Fact]
    public void One_begins_with_an_open_view()
    {
        foreach (IslandLand land in Islands.Value) Assert.False(land.Plants.InTheWay(land.Start, 24));
    }

    /// <summary>
    /// They set out for a river from the midst of a wood. Neither they nor the dog are ever in a trunk, though many stand in the straight
    /// way. Then they hold the stick toward a trunk, and come up against it but not into it.
    /// </summary>
    [Fact]
    public void They_walk_through_a_wood_and_never_through_a_trunk()
    {
        using EngineTestHost host = EngineTestHost.Create();
        Stage stage = Loaded.Begin(host, "island");
        stage.Play.Waits = true;
        IslandScene scene = (IslandScene)stage.Scene;
        IslandLand land = scene.Land!;
        Vector3 spot = land.On(-3042, -982), river = Assert.NotNull(IslandPlaces.Nearest(land.Places.Rivers, spot));
        Assert.True(land.Plants.Trees(spot.X - 24, spot.Z - 24, 48).Count > 35);
        Stand(spot);
        Assert.True(scene.Trunks!.Count > 300);
        List<Fact> here = [];
        scene.Here(here);
        Assert.Contains(here, fact => fact.Words == "trees stand all round you, mostly oaks");
        float nearest = float.PositiveInfinity;
        const float walks = 200;
        Vector3 way = Vector3.Normalize(river - spot);
        Assert.True(Enumerable.Range(0, (int)walks * 2).Count(half => Room(spot + way * (half / 2f), stage.Player.Size.Radius) < 0) > 5, "No trunks stand in the straight way.");

        Assert.Null(host.Call(_ => stage.Ask(new("go", "river"))));
        Live(100, () => Vector2.Distance(Flat(stage.Player.Feet), Flat(spot)) > walks);
        Assert.True(Vector2.Distance(Flat(stage.Player.Feet), Flat(spot)) > walks, $"They stopped short at {stage.Player.Feet}.");
        // The trunks have eight sides, so that one comes a little nearer than to a round one.
        Assert.InRange(nearest, -.05f, 1);

        Assert.Null(host.Call(_ => stage.Ask(new("go", "tree"))));
        Live(60, () => false);
        Plant tree = scene.Trunks.Nearest(stage.Player.Feet, 5)!.Value;
        Assert.InRange(Room(stage.Player.Feet, stage.Player.Size.Radius), 0, 1);
        nearest = float.PositiveInfinity;
        host.Call(_ =>
        {
            stage.Player.LookAt(tree.Foot + Vector3.UnitY * 1.6f);
            Assert.Null(stage.Ask(new("hold", "forward", 2)));
        });
        Live(3, () => false);
        Assert.InRange(nearest, -.05f, .05f);
        host.Call(_ => stage.Dispose());

        void Live(int most, Func<bool> done)
        {
            bool goes = true;
            int steps = 0;
            while (goes && !done())
            {
                Assert.True(steps < most * 60, $"They are still at {stage.Player.Feet}.");
                Loaded.Wait(host, () => stage);
                goes = host.Call(_ =>
                {
                    for (int i = 0; i < 60 && steps < most * 60; i++)
                    {
                        // A busy machine may pause mid-walk while ground loads ahead; wait and go on instead of ending the walk early.
                        if (!stage.Step(Step)) return scene.Loads;
                        steps++;
                        nearest = MathF.Min(nearest, MathF.Min(Room(stage.Player.Feet, stage.Player.Size.Radius), Room(scene.Dog!.Feet, IslandDog.Body.Radius)));
                    }
                    return true;
                });
            }
            // They walk faster here than the ground may load, and nothing can be asked for until it has.
            Loaded.Wait(host, () => stage);
        }

        void Stand(Vector3 at)
        {
            host.Call(_ => scene.Brings(at, 0));
            Loaded.Wait(host, () => stage);
            Assert.InRange(Vector2.Distance(Flat(stage.Player.Feet), Flat(at)), 0, .1f);
        }

        float Room(Vector3 at, float wide) => land.Plants.Trees(at.X - 3, at.Z - 3, 6).Select(tree => Vector2.Distance(Flat(tree.Foot), Flat(at)) - tree.Trunk - wide).DefaultIfEmpty(9).Min();
        static Vector2 Flat(Vector3 at) => new(at.X, at.Z);
    }

    /// <summary>One tree stands for all that are about them, and it is always the nearest.</summary>
    [Fact]
    public void In_words_they_are_told_of_one_tree_and_can_go_to_it()
    {
        using Game game = new();
        game.Do("start island");
        game.Do("island 10");
        Now now = game.Do("look").Now!;
        Assert.DoesNotContain(now.You, fact => fact.Words.Contains("all round you"));
        Shown tree = Assert.Single(now.Sees.Concat(now.Knows), one => one.Name == "tree");
        List<Thing> things = [];
        game.Stage.Scene.About(things);
        Assert.Equal(((IslandScene)game.Stage.Scene).Land!.Plants.Trees(game.Stage.Player.Feet.X - 42, game.Stage.Player.Feet.Z - 42, 84)
            .MinBy(one => Vector2.Distance(new(one.Foot.X, one.Foot.Z), new(game.Stage.Player.Feet.X, game.Stage.Player.Feet.Z))).Foot, things.Single(thing => thing.Id == "tree").Feet);
        Assert.True(tree.At.Far > 20);
        Assert.EndsWith("You are beside tree.", game.Do("go tree").Came);
        Assert.InRange(Assert.Single(game.Do("look").Now!.Sees, one => one.Name == "tree").At.Far, 0, 1.5);
    }

    /// <summary>The plants are drawn about whoever looks, and the trunks stay solid about the player. The world waits for no plant.</summary>
    [Fact]
    public void The_plants_follow_the_view_and_the_trunks_the_player()
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window) = Loaded.Open(host, "island");
        Stage stage = product.Stage;
        host.Call(_ => window.GoOn());
        IslandScene scene = (IslandScene)stage.Scene;
        Assert.False(scene.Loads);
        Drawn();
        IslandLand land = scene.Land!;
        Assert.True(host.Call(_ => scene.Woods!.Count) is { Plants: > 50_000, Clumps: > 1000 });
        int trunks = scene.Trunks!.Count;

        // Over the sea grows nothing, and the nearest tree is still the one by the player.
        host.Call(_ =>
        {
            stage.View.Lift();
            stage.View.GoOver(3900, 3900, 200, default);
        });
        Drawn();
        Assert.Equal((0ul, trunks), (host.Call(_ => scene.Woods!.Count.Clumps), scene.Trunks!.Count));

        // Right over a tree nobody can be set down, and a step beside it they can.
        Plant tree = land.Plants.Trees(-3042, -982, 40).First(one => !land.Plants.InTheWay(one.Foot + new Vector3(1.5f, 0, 0), .4f));
        Assert.Equal(LandingStop.NoRoom, scene.Under(tree.Foot + Vector3.UnitY * 50, stage.Player.Size, stage.Player.Steepest).Stop);
        Assert.Equal(LandingStop.None, scene.Under(tree.Foot + new Vector3(1.5f, 50, 0), stage.Player.Size, stage.Player.Steepest).Stop);
        host.Call(_ => product.Dispose());

        void Drawn()
        {
            for (int i = 0; ; i++)
            {
                host.Call(_ => window.Update(1));
                if (scene.Woods is { } woods && host.Call(_ => woods.IsDrawn)) return;
                Assert.True(i < 20_000, "The plants never come.");
                Thread.Sleep(1);
            }
        }
    }
}
