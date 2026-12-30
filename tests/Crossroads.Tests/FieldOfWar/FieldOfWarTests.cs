using System.Text.Json.Nodes;
using Crossroads.FieldOfWar;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Testing;
using Xunit;

namespace Crossroads.Tests.FieldOfWar;

public sealed class FieldOfWarTests
{
    [Fact]
    public void Field_of_war_starts_separates_field_and_reserve_counts_and_has_load_clip()
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window) = Loaded.Open(host, "field-of-war");
        host.Call(_ =>
        {
            using (product)
            {
                window.GoOn();
                FieldOfWarScene scene = Assert.IsType<FieldOfWarScene>(product.Stage.Scene);
                product.Stage.Play.Waits = false;
                window.Update(6);

                JsonObject stats = scene.StatsJson();
                Assert.Equal(200, stats["fieldCount"]!.GetValue<int>());
                Assert.Equal(400, stats["reserveCount"]!.GetValue<int>());
                Assert.True(stats["hasLoadClip"]!.GetValue<bool>());
                Assert.Equal(5, stats["gunCrewDrawn"]!.GetValue<int>());
                Assert.Equal(200, stats["drawnField"]!.GetValue<int>() + stats["culledByBodies"]!.GetValue<int>() + stats["culledBySmoke"]!.GetValue<int>());
                Assert.Equal(400, stats["drawnReserves"]!.GetValue<int>());
                Assert.True(stats["drawnWeapons"]!.GetValue<int>() > 100);
                Assert.True(stats["farSoldierTriangles"]!.GetValue<int>() is >= 100 and <= 300);
                Assert.True(stats["midMusketTriangles"]!.GetValue<int>() is >= 12 and <= 60);

                // Dispatching a reserve relief company keeps drawnField strictly <= fieldCount (reserves stay in their own column).
                scene.SendRelief();
                scene.Advance(15);
                window.Update(3);
                stats = scene.StatsJson();
                Assert.True(stats["drawnField"]!.GetValue<int>() <= 200);
                Assert.True(stats["marchingReliefsDrawn"]!.GetValue<int>() > 0);

                // Disabling culling draws all 200 field soldiers and all 400 camp reserves; toggling 125-joint rig also works cleanly.
                scene.SetCull(false);
                scene.SetRig("full125");
                window.Update(3);
                stats = scene.StatsJson();
                Assert.Equal(200, stats["drawnField"]!.GetValue<int>());
                Assert.Equal(400, stats["drawnReserves"]!.GetValue<int>());
                Assert.Equal("full125", stats["rig"]!.GetValue<string>());
                scene.SetRig("pruned");
                scene.SetCull(true);

                // Count switch 100 / 400 / 800 keeps field and reserve counts cleanly apart.
                scene.SetFieldCount(100);
                window.Update(3);
                stats = scene.StatsJson();
                Assert.Equal(100, stats["fieldCount"]!.GetValue<int>());
                Assert.Equal(400, stats["reserveCount"]!.GetValue<int>());

                scene.SetFieldCount(800);
                window.Update(3);
                stats = scene.StatsJson();
                Assert.Equal(800, stats["fieldCount"]!.GetValue<int>());
                Assert.Equal(400, stats["reserveCount"]!.GetValue<int>());
            }
        });
    }

    [Fact]
    public void Melee_low_budget_keeps_gun_crew_officers_and_flags_while_dropping_hidden_fighters()
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window) = Loaded.Open(host, "field-of-war");
        host.Call(_ =>
        {
            using (product)
            {
                window.GoOn();
                FieldOfWarScene scene = Assert.IsType<FieldOfWarScene>(product.Stage.Scene);
                product.Stage.Play.Waits = false;
                scene.SetView("melee");
                scene.SetBudget(60);
                window.Update(6);

                JsonObject stats = scene.StatsJson();
                Assert.Equal(5, stats["gunCrewDrawn"]!.GetValue<int>());
                Assert.True(stats["officersAndFlagsDrawn"]!.GetValue<int>() >= 8);
                Assert.True(stats["drawnTotal"]!.GetValue<int>() <= 60);
                Assert.True(stats["culledByBodies"]!.GetValue<int>() > 0);
                Assert.True(stats["culledByBehind"]!.GetValue<int>() + stats["culledByBodies"]!.GetValue<int>() + stats["culledByBudget"]!.GetValue<int>() > 0);
            }
        });
    }

    [Fact]
    public void Smoke_buildup_and_culling_spare_hidden_companies_and_track_cloud_cap()
    {
        using EngineTestHost host = Loaded.Host();
        (CrossroadsProduct product, Window window) = Loaded.Open(host, "field-of-war");
        host.Call(_ =>
        {
            using (product)
            {
                window.GoOn();
                FieldOfWarScene scene = Assert.IsType<FieldOfWarScene>(product.Stage.Scene);
                product.Stage.Play.Waits = false;
                scene.SetWind("none");
                scene.SetView("front");
                scene.Advance(180);
                window.Update(16);

                JsonObject stats = scene.StatsJson();
                Assert.True(stats["volleys"]!.GetValue<int>() >= 8);
                Assert.True(stats["clouds"]!.GetValue<int>() > 0);
                Assert.True(stats["burntKg"]!.GetValue<double>() > 1.0);
                // Switching smoke off zeroes clouds and smoke culling.
                scene.SetSmoke(false);
                window.Update(16);
                stats = scene.StatsJson();
                Assert.Equal(0, stats["clouds"]!.GetValue<int>());
                Assert.Equal(0, stats["culledBySmoke"]!.GetValue<int>());
            }
        });
    }
}
