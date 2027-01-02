using System.Numerics;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Testing;
using RustyWorlds.Presentation;

namespace Crossroads.Tests.Island;

/// <summary>
/// Real-Engine tests for Mount &amp; Blade-style island overland travel (#13491–#13494):
/// routing, speed scaling, pace/stamina, camp/rest, caravan/patrol/bandit sightings &amp; encounters,
/// seamless 3D drop-in/zoom-out, and save/load round-trip persistence.
/// </summary>
public sealed class IslandTravelTests
{
    [Fact]
    public void Overland_travel_builds_real_network_and_three_living_parties()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            IslandScene scene = On(stage);
            IslandTravel tr = scene.Travel!;
            Assert.NotNull(tr);
            Assert.False(tr.IsOpen);
            Assert.True(tr.Graph.Network.Roads.Count >= 1);
            Assert.True(tr.Graph.Landmarks.Count >= 4);
            Assert.Equal(3, tr.Parties.All.Count);
            Assert.NotNull(tr.Parties.Find(IslandParties.CaravanId));
            Assert.NotNull(tr.Parties.Find(IslandParties.PatrolId));
            Assert.NotNull(tr.Parties.Find(IslandParties.BanditsId));

            tr.Open();
            Assert.True(tr.IsOpen);
            Assert.True(scene.TravelOpen);
            Assert.NotNull(scene.OverheadCamera);
            TravelScreenState? facts = scene.OverlandTravel;
            Assert.NotNull(facts);
            Assert.True(facts!.Active);
            Assert.Equal("Crossroads Island", facts.Title);
            Assert.Equal(tr.Graph.Landmarks.Count, facts.Markers.Count(m => !m.IsParty));

            stage.Dispose();
        });
    }

    [Fact]
    public void Click_to_travel_speed_scaling_pace_stamina_and_camp_work_on_shared_clock()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            IslandScene scene = On(stage);
            IslandTravel tr = scene.Travel!;
            tr.Open();

            IslandLandmark dest = tr.Graph.FindLandmark(IslandTravelGraph.ShelterId)
                ?? tr.Graph.Landmarks.Last();
            Vector3 startPos = tr.CurrentWorldPosition;
            double startHour = scene.Life.Clock.Now;

            Assert.True(tr.TravelToId(dest.Id));
            Assert.Equal(dest.Name, tr.Travel.Destination);

            // Forced march at 4× moves noticeably further than 1× normal over the same real seconds.
            tr.Handle(new("speed", Id: "1x", Value: 1));
            tr.Handle(new("pace", Id: "normal"));
            tr.Step(0.5f);
            float distAfter1x = IslandTravelGraph.Flat(startPos, tr.CurrentWorldPosition);
            double staminaAfter1x = tr.Stamina;
            Assert.True(distAfter1x > 1f, $"Expected movement after 1x step, got {distAfter1x:0.00} m");

            tr.Handle(new("speed", Id: "4x", Value: 4));
            tr.Handle(new("pace", Id: "forced"));
            Vector3 before4x = tr.CurrentWorldPosition;
            tr.Step(0.5f);
            float distDelta4x = IslandTravelGraph.Flat(before4x, tr.CurrentWorldPosition);
            Assert.True(distDelta4x > distAfter1x * 3.0f, $"Expected 4x forced ({distDelta4x:0.0}) > 3× 1x normal ({distAfter1x:0.0})");
            Assert.True(tr.Stamina < staminaAfter1x, "Forced march must drain stamina");
            Assert.True(scene.Life.Clock.Now > startHour, "Shared world clock must advance during overland march");

            // Pause freezes travel position and clock.
            tr.Handle(new("speed", Id: "pause", Value: 0));
            Vector3 pausedPos = tr.CurrentWorldPosition;
            double pausedHour = scene.Life.Clock.Now;
            tr.Step(2.0f);
            Assert.Equal(pausedPos, tr.CurrentWorldPosition);
            Assert.Equal(pausedHour, scene.Life.Clock.Now);

            // Camp advances 4 hours, consumes 1 ration, and restores stamina to 100%.
            int rationsBefore = tr.Rations;
            double hourBeforeCamp = scene.Life.Clock.Now;
            Assert.True(tr.Camp());
            Assert.Equal(rationsBefore - 1, tr.Rations);
            Assert.Equal(100.0, tr.Stamina);
            Assert.Equal(hourBeforeCamp + 4.0, scene.Life.Clock.Now, 3);

            stage.Dispose();
        });
    }

    [Fact]
    public void Living_parties_move_on_shared_clock_and_encounters_resupply_share_rumours_and_spawn_combat()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            IslandScene scene = On(stage);
            IslandTravel tr = scene.Travel!;
            tr.Open();

            // Parties advance deterministically with the shared clock.
            Vector3 c0 = tr.Parties.Caravan.SpotAt(scene.Life.Clock.Now).Feet;
            Vector3 p0 = tr.Parties.Patrol.SpotAt(scene.Life.Clock.Now).Feet;
            Vector3 b0 = tr.Parties.Bandits.SpotAt(scene.Life.Clock.Now).Feet;
            scene.Life.Clock.Begin("watch", 0.25);
            scene.Life.Clock.Pass();
            Assert.True(IslandTravelGraph.Flat(c0, tr.Parties.Caravan.SpotAt(scene.Life.Clock.Now).Feet) > 10f);
            Assert.True(IslandTravelGraph.Flat(p0, tr.Parties.Patrol.SpotAt(scene.Life.Clock.Now).Feet) > 10f);
            Assert.True(IslandTravelGraph.Flat(b0, tr.Parties.Bandits.SpotAt(scene.Life.Clock.Now).Feet) > 10f);

            // Caravan encounter resupplies rations.
            Assert.True(tr.Camp()); // spend 1 ration so there is room to gain
            int rationsAfterCamp = tr.Rations;
            tr.OpenEncounterForParty(tr.Parties.Caravan, forced: false);
            Assert.NotNull(tr.ActiveEncounter);
            tr.Handle(new("encounter-action", Id: tr.ActiveEncounter!.Id, Action: "trade"));
            Assert.True(tr.Rations > rationsAfterCamp);
            tr.Handle(new("encounter-action", Id: tr.ActiveEncounter.Id, Action: "leave"));
            Assert.Null(tr.ActiveEncounter);

            // Patrol encounter shares sightings of the bandits.
            tr.OpenEncounterForParty(tr.Parties.Patrol, forced: false);
            tr.Handle(new("encounter-action", Id: tr.ActiveEncounter!.Id, Action: "report"));
            Assert.Contains("raiders", tr.StatusMessage, StringComparison.OrdinalIgnoreCase);
            tr.Handle(new("encounter-action", Id: tr.ActiveEncounter.Id, Action: "leave"));

            // Bandit ambush drops straight into live 3D melee with 3 armed raiders.
            tr.OpenEncounterForParty(tr.Parties.Bandits, forced: true);
            Assert.True(tr.ActiveEncounter!.Forced);
            tr.Handle(new("encounter-action", Id: tr.ActiveEncounter.Id, Action: "dismiss"));
            Assert.NotNull(tr.ActiveEncounter); // forced ambush refuses dismiss
            tr.Handle(new("encounter-action", Id: tr.ActiveEncounter.Id, Action: "attack"));
            Assert.False(tr.IsOpen);
            Assert.Equal(3, tr.Parties.LiveRaiders.Count);
            Assert.True(tr.Parties.HasActiveAmbush);

            // Direct player strike damages a raider and eventually defeats them.
            LiveRaider captain = tr.Parties.LiveRaiders[0];
            Vector3 eyes = captain.Feet + Vector3.UnitY * 1.6f - Vector3.UnitZ * 1.8f;
            Assert.True(tr.TryPlayerStrike(eyes, Vector3.UnitZ, out string? _));
            Assert.True(captain.Health < captain.MaxHealth);
            Assert.True(tr.TryPlayerShoot(eyes, Vector3.UnitZ, out string? _));
            Assert.False(captain.Alive);

            stage.Dispose();
        });
    }

    [Fact]
    public void Seamless_drop_in_zoom_out_and_save_load_round_trip_preserve_travel_state()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        Loaded.Wait(host, () => stage);
        (Vector3 expectedPos, string expectedPace, double expectedScale, int expectedRations, double expectedStamina) = host.Call(_ =>
        {
            IslandScene scene = On(stage);
            IslandTravel tr = scene.Travel!;
            tr.Open();
            tr.Handle(new("pace", Id: "careful"));
            tr.Handle(new("speed", Id: "2x", Value: 2));
            tr.TravelToId(IslandTravelGraph.ShelterId);
            tr.Step(0.6f);
            tr.Camp();
            Vector3 pos = tr.CurrentWorldPosition;
            Assert.Null(stage.Ask(new("save")));
            return (pos, tr.PaceId, tr.TimeScale, tr.Rations, tr.Stamina);
        });

        host.Call(_ => stage.Reload());
        Loaded.Wait(host, () => stage);
        host.Call(_ =>
        {
            IslandScene scene = On(stage);
            IslandTravel tr = scene.Travel!;
            Assert.True(tr.IsOpen);
            Assert.Equal(expectedPace, tr.PaceId);
            Assert.Equal(expectedScale, tr.TimeScale);
            Assert.Equal(expectedRations, tr.Rations);
            Assert.Equal(expectedStamina, tr.Stamina, 2);
            Assert.True(IslandTravelGraph.Flat(expectedPos, tr.CurrentWorldPosition) < 1.5f);

            // Drop seamlessly into 3D world right where the party stands.
            tr.Close(stepIntoWorld: true);
            Assert.False(tr.IsOpen);
            Assert.Null(scene.OverheadCamera);
            stage.Dispose();
        });
    }

    private static IslandScene On(Stage stage) => (IslandScene)stage.Scene;
}
