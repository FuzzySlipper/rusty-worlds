using System.Numerics;
using System.Text.Json;
using Crossroads.Player;
using Crossroads.Ring;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Ring;

/// <summary>Saving and restoring fights in the ring: blows, lunges, arrows, guards, spells, kept-up beams, and scene reloads.</summary>
public sealed class RingSaveTests
{
    private const float Seconds = 1f / 60;
    private static readonly Vector3 North = -Vector3.UnitZ;

    [Fact]
    public void Saving_mid_lunge_and_mid_your_blow_reproduces_the_same_fight()
    {
        RingValues values = new();
        RingFight straight = new(values, null);
        straight.Begin(new(0, 0, -2.2f), new(0, 0, 3));
        Vector3 eyes = new(0, 1.65f, 3);

        // Advance until the enemy begins a blow.
        for (int i = 0; i < 400 && straight.Foes[0].UnderWay is null; i++) straight.Step(Seconds, new(0, 0, 3), eyes, North);
        Assert.NotNull(straight.Foes[0].UnderWay);
        straight.Step(.15f, new(0, 0, 3), eyes, North);
        Assert.True(straight.Strike(hard: false));
        straight.Step(.05f, new(0, 0, 3), eyes, North);

        string json = JsonSerializer.Serialize(straight.Save(), AsJson.Whole);
        RingFight loaded = new(new RingValues(), null);
        loaded.Restore(JsonSerializer.Deserialize<RingSave>(json, AsJson.Whole)!);

        for (int i = 0; i < 180; i++)
        {
            straight.Step(Seconds, new(0, 0, 3), eyes, North);
            loaded.Step(Seconds, new(0, 0, 3), eyes, North);
        }
        Assert.Equal(straight.Everything, loaded.Everything);
    }

    [Fact]
    public void Saving_with_a_fireball_in_flight_and_a_beam_under_way_reproduces_the_same_fight()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage straightStage = new(engine, new PlayerTuning(), "ring");
            RingScene straightScene = (RingScene)straightStage.Scene;
            straightScene.Values.Reset();
            straightScene.Values.Choose(RingValues.Sword);
            straightScene.Values.Set(RingValues.All.First(d => d.Owner == RingValues.Sword && d.Name == "waits"), 5);

            // Step until the fireball is in flight, then save and restore into a second fight.
            RingFight straight = straightScene.Fight;
            straight.Begin(new(0, 0, -5), default);
            Vector3 feet = straight.You, eyes = feet + Vector3.UnitY * 1.65f;
            straight.Step(Seconds, feet, eyes, North);
            Assert.Null(straight.Casting!.Cast(Casting.Fireball, North));
            for (int i = 0; i < 120 && !straight.YourSpellFlies; i++) straight.Step(Seconds, feet, eyes, North);
            Assert.True(straight.YourSpellFlies);

            string json = JsonSerializer.Serialize(straight.Save(), AsJson.Whole);
            RingFight loaded = new(new RingValues(), straightScene.Ground.Barriers) { Rules = EmptyHands.Rules };
            loaded.Restore(JsonSerializer.Deserialize<RingSave>(json, AsJson.Whole)!);
            Assert.True(loaded.YourSpellFlies);

            for (int i = 0; i < 150; i++)
            {
                straight.Step(Seconds, feet, eyes, North);
                loaded.Step(Seconds, feet, eyes, North);
            }
            Assert.Equal(straight.Everything, loaded.Everything);
            Assert.Equal(1, loaded.YouStruck);

            // Now save in the middle of a timed kept-up beam (lets > 0) and confirm both fights match to the end.
            Assert.Null(straight.Casting!.Keeps(Casting.Beam, North, 1.5f));
            for (int i = 0; i < 90 && Casting.KeepsUp(straight.Casting.Yours) != Casting.Beam; i++) straight.Step(Seconds, feet, eyes, North);
            Assert.Equal(Casting.Beam, Casting.KeepsUp(straight.Casting.Yours));

            string beamJson = JsonSerializer.Serialize(straight.Save(), AsJson.Whole);
            RingFight loadedBeam = new(new RingValues(), straightScene.Ground.Barriers) { Rules = EmptyHands.Rules };
            loadedBeam.Restore(JsonSerializer.Deserialize<RingSave>(beamJson, AsJson.Whole)!);
            Assert.Equal(Casting.Beam, Casting.KeepsUp(loadedBeam.Casting!.Yours));

            for (int i = 0; i < 180; i++)
            {
                straight.Step(Seconds, feet, eyes, North);
                loadedBeam.Step(Seconds, feet, eyes, North);
            }
            Assert.Equal(straight.Everything, loadedBeam.Everything);
        });
    }

    [Fact]
    public void Reloading_the_ring_scene_keeps_a_blow_and_spell_without_saying_anything_was_lost_and_ends_your_held_beam()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "ring");
            stage.Play.Waits = true;
            stage.Typist = new Typist(stage);
            RingScene ring = (RingScene)stage.Scene;
            ring.Values.Reset();
            ring.Values.Choose(RingValues.Sword);
            ring.Values.Set(RingValues.All.First(d => d.Owner == RingValues.Sword && d.Name == "waits"), 5);
            ring.Fight.Begin(new(0, 0, -5), ring.PlayerFeet);
            ring.Look(North);
            stage.Step(Seconds);

            // Fire a fireball and wait until it is in flight.
            Assert.Null(ring.Fight.Casting!.Cast(Casting.Fireball, North));
            for (int i = 0; i < 120 && !ring.Fight.YourSpellFlies; i++) stage.Step(Seconds);
            Assert.True(ring.Fight.YourSpellFlies);

            Assert.Null(stage.Ask(new("reload")));
            Assert.Equal("You go on from the save. Nothing that you know of was under way.", ((ITypedGame)stage).Outcome);
            RingScene reloaded = (RingScene)stage.Scene;
            Assert.NotSame(ring, reloaded);
            Assert.True(reloaded.Fight.YourSpellFlies);

            for (int i = 0; i < 150 && (reloaded.Fight.YourSpellFlies || reloaded.Fight.CastsNow); i++) stage.Step(Seconds);
            Assert.Equal(1, reloaded.Fight.YouStruck);

            // A key-held beam (seconds == 0) ends on reload since the key is no longer held.
            Assert.Null(reloaded.Fight.Casting!.Keeps(Casting.Beam, North, 0));
            for (int i = 0; i < 90 && Casting.KeepsUp(reloaded.Fight.Casting.Yours) != Casting.Beam; i++) stage.Step(Seconds);
            Assert.Equal(Casting.Beam, Casting.KeepsUp(reloaded.Fight.Casting.Yours));

            Assert.Null(stage.Ask(new("reload")));
            RingScene afterBeam = (RingScene)stage.Scene;
            for (int i = 0; i < 5; i++) stage.Step(Seconds);
            Assert.Null(Casting.KeepsUp(afterBeam.Fight.Casting!.Yours));
        });
    }
}
