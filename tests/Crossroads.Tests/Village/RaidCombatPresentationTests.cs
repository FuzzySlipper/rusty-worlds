using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Presentation;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>
/// Real <see cref="EngineTestHost"/> verification of third-person raid combat presentation in <see cref="VillageScene"/>:
/// hand-attached forged steel swords via <see cref="HeldProp"/>, <see cref="CombatTiming"/>-synced combo swings,
/// <see cref="MotionSequence"/> hit-connect reactions (<c>Flinch</c> / <c>Stagger</c>), live <see cref="HumanoidRagdoll"/>
/// physics with Village ground collision &amp; settling, grounded weapon drops, and 0 B/frame steady-state allocations.
/// </summary>
public sealed class RaidCombatPresentationTests
{
    private const float Dt = VillagePlay.Seconds;

    [Fact]
    public void Raid_attaches_swords_swings_combos_and_triggers_hit_reactions()
    {
        using EngineTestHost host = Loaded.Host();
        VillageScene? scene = null;
        try
        {
            scene = host.Call(engine =>
            {
                VillageScene s = new(new Making(engine, new PlayTime()), new HomelyRules(), raiders: 6);
                s.Look(-Vector3.UnitZ);
                s.Publish();
                return s;
            });

            bool sawRaiderSwordAttached = false;
            bool sawGuardSwordAttached = false;
            HashSet<Move> observedSwordSwings = [];
            HashSet<string> observedReactionClips = new(StringComparer.Ordinal);
            HashSet<ActorId> reactedActors = [];
            bool sawReactionResume = false;

            // Step across individual Engine calls so AnimationInstance poses are genuinely evaluated each tick.
            for (int frame = 0; frame < 240; frame++)
            {
                host.Call(_ =>
                {
                    scene.Look(-Vector3.UnitZ);
                    scene.Step(Dt, scene.PlayerFeet);
                    scene.Publish();

                    ActorId guard = scene.Village.Guard;
                    if (scene.Combat.TryGetHeldProp(guard, out HeldProp guardProp) && guardProp.IsHeld)
                    {
                        var hang = scene.World.HangsOn(VillageCombat.WeaponLocalIdOf(guard));
                        if (hang is { Joint: "hand_r" })
                            sawGuardSwordAttached = true;
                    }

                    foreach (ActorId raider in scene.Village.Raiders)
                    {
                        if (scene.Combat.TryGetHeldProp(raider, out HeldProp raiderProp) && raiderProp.IsHeld)
                        {
                            var hang = scene.World.HangsOn(VillageCombat.WeaponLocalIdOf(raider));
                            if (hang is { Joint: "hand_r" })
                                sawRaiderSwordAttached = true;
                        }
                    }

                    foreach (ActorId who in scene.Village.Roster.Here)
                    {
                        if (who == scene.Village.Player) continue;
                        if (scene.Village.Roster.TryGet(who, out Rusty.Engine.Entities.Actor? actor))
                        {
                            Doing doing = actor.Get<Doing>();
                            if (doing.Now == Stance.Striking && doing.Attack?.Name == "sword")
                            {
                                Blowing? blow = VillageCombat.SelectBlow(doing, Weapon.Sword);
                                if (blow is { } b)
                                {
                                    observedSwordSwings.Add(b.Move);
                                    Assert.InRange(b.Along, 0f, 1f);
                                }
                            }
                        }

                        if (scene.Combat.TryGetReaction(who, out string clip, out float norm))
                        {
                            Assert.True(clip is "Flinch" or "Stagger", $"Unexpected hit reaction clip '{clip}'.");
                            Assert.InRange(norm, 0f, 1f);
                            observedReactionClips.Add(clip);
                            reactedActors.Add(who);
                        }
                        else if (reactedActors.Contains(who) && scene.Village.Ledger.FateOf(who) == Fate.Alive)
                        {
                            sawReactionResume = true;
                        }
                    }
                });

                if (sawRaiderSwordAttached && sawGuardSwordAttached && observedSwordSwings.Count >= 2 && observedReactionClips.Count > 0 && sawReactionResume)
                    break;
            }

            Assert.True(sawRaiderSwordAttached, "Expected raiders to attach forged steel swords onto hand_r via HeldProp.");
            Assert.True(sawGuardSwordAttached, "Expected fighting guard to attach forged steel sword onto hand_r via HeldProp.");
            Assert.True(observedSwordSwings.Count >= 2, $"Expected alternating sword combo swings via CombatTiming, saw: {string.Join(", ", observedSwordSwings)}");
            Assert.NotEmpty(observedReactionClips);
            Assert.True(scene.Combat.TotalReactionsTriggered > 0, "Expected connecting raid blows to trigger MotionSequence hit reactions.");
            Assert.True(sawReactionResume, "Expected a struck fighter's MotionSequence reaction to chain cleanly back to base stance.");
        }
        finally
        {
            host.Call(_ => scene?.Dispose());
        }
    }

    [Fact]
    public void Lethal_blow_spawns_ragdoll_catches_on_ground_settles_and_drops_weapon()
    {
        using EngineTestHost host = Loaded.Host();
        VillageScene? scene = null;
        VillageScene? reloaded = null;
        try
        {
            scene = host.Call(engine =>
            {
                VillageScene s = new(new Making(engine, new PlayTime()), new HomelyRules(), raiders: 6);
                s.Look(-Vector3.UnitZ);
                s.Publish();
                return s;
            });

            // Advance a couple frames so every fighter's AnimationInstance has an evaluated Engine pose and raiders clash with the guard.
            for (int i = 0; i < 6; i++)
            {
                host.Call(_ =>
                {
                    scene.Look(-Vector3.UnitZ);
                    scene.Step(Dt, scene.PlayerFeet);
                    scene.Publish();
                });
            }

            ActorId victim = default;
            Vector3 strikeDirection = Vector3.Zero;
            Vector3 victimDeathFeet = Vector3.Zero;
            Vector3 initialPelvis = Vector3.Zero;

            // Land a real lethal sword blow from the guard onto the first raider during live combat.
            host.Call(_ =>
            {
                ActorId guard = scene.Village.Guard;
                victim = scene.Village.Raiders.First();
                Standing guardStanding = scene.Village.Roster.StandingOf(guard);
                Standing raiderStanding = scene.Village.Roster.StandingOf(victim);
                victimDeathFeet = raiderStanding.Feet;
                Vector3 delta = (raiderStanding.Feet - guardStanding.Feet) with { Y = 0f };
                strikeDirection = Vector3.Normalize(delta);

                scene.Village.Harm.Hurt(victim, new Blow(200, "sword", guard));
                Assert.Equal(Fate.Dead, scene.Village.Ledger.FateOf(victim));

                scene.Step(Dt, scene.PlayerFeet);
                scene.Publish();

                Assert.True(scene.Combat.TryGetRagdoll(victim, out HumanoidRagdoll ragdoll), "Expected live HumanoidRagdoll to spawn on lethal blow.");
                Assert.False(ragdoll.IsDisposed);
                Assert.True(scene.Combat.IsDynamicsStepping, "Expected DynamicsWorld to step while ragdoll is active.");
                initialPelvis = ragdoll.RootPosition;
                Assert.InRange(initialPelvis.Y, 0.55f, 1.35f);

                Assert.True(scene.Combat.TryGetDroppedWeapon(victim, out Transform dropped, out Weapon weapon), "Expected dead raider's sword to drop onto the village ground.");
                Assert.Same(Weapon.Sword, weapon);
                Assert.InRange(dropped.Translation.Y, 0.01f, 0.06f);
                Vector3 droppedShaft = Vector3.Transform(Vector3.UnitY, dropped.Rotation);
                Assert.True(MathF.Abs(droppedShaft.Y) < 0.01f, $"Expected dropped sword to lie flat on ground, got shaft.Y={droppedShaft.Y}");
                float horizDist = Vector2.Distance(new(dropped.Translation.X, dropped.Translation.Z), new(victimDeathFeet.X, victimDeathFeet.Z));
                Assert.True(horizDist < 1.5f, $"Expected dropped sword near fallen raider, got {horizDist:F2} m away.");
            });

            // Step physics across frames until Engine reports IsResting == true.
            bool sawActiveMotion = false;
            int restedStep = -1;
            Vector3 finalPelvis = Vector3.Zero;

            for (int step = 0; step < 600; step++)
            {
                bool done = host.Call(_ =>
                {
                    scene.Step(Dt, scene.PlayerFeet);
                    scene.Publish();

                    Assert.True(scene.Combat.TryGetRagdoll(victim, out HumanoidRagdoll ragdoll));
                    ReadOnlySpan<Transform> bones = ragdoll.Bones;
                    Assert.Equal(ragdoll.Rig.BoneCount, bones.Length);
                    for (int b = 0; b < bones.Length; b++)
                    {
                        Assert.True(IsFinite(bones[b].Translation), $"Non-finite bone {b} translation at step {step}");
                        Assert.True(IsFinite(bones[b].Rotation), $"Non-finite bone {b} rotation at step {step}");
                        Assert.True(bones[b].Translation.Length() < 60f, $"Bone {b} exploded at step {step}: {bones[b].Translation}");
                    }

                    if (step < 30 && !ragdoll.IsResting) sawActiveMotion = true;
                    if (step >= 30 && ragdoll.IsResting)
                    {
                        finalPelvis = ragdoll.RootPosition;
                        return true;
                    }
                    return false;
                });

                if (done)
                {
                    restedStep = step;
                    break;
                }
            }

            Assert.True(sawActiveMotion, "Expected ragdoll to be actively tumbling before settling.");
            Assert.True(restedStep >= 0, "Expected ragdoll to settle to IsResting == true within 600 steps.");
            Assert.False(scene.Combat.IsDynamicsStepping, "Expected DynamicsWorld stepping to pause once all ragdolls are resting.");

            // Ground collision caught the falling body cleanly and strike impulse moved it along the strike vector.
            Assert.True(finalPelvis.Y < initialPelvis.Y - 0.30f, $"Expected pelvis to collapse to ground: initialY={initialPelvis.Y:F3}, finalY={finalPelvis.Y:F3}");
            Assert.True(finalPelvis.Y > -0.15f, $"Expected Village ground collision to catch pelvis above y=-0.15: finalY={finalPelvis.Y:F3}");
            float alongStrike = Vector3.Dot((finalPelvis - initialPelvis) with { Y = 0f }, strikeDirection);
            Assert.True(alongStrike > 0.15f, $"Expected directional strike impulse to knock pelvis along strike direction: alongStrike={alongStrike:F3}m");

            // Verify cold-loaded dead actor from a save falls back cleanly to Move.Lie (no ragdoll spawned).
            Func<Making, IScene> kept = host.Call(_ => scene.Kept());
            host.Call(engine =>
            {
                scene.Dispose();
                scene = null;

                reloaded = (VillageScene)kept(new Making(engine, new PlayTime()));
                reloaded.Look(-Vector3.UnitZ);
                reloaded.Step(Dt, reloaded.PlayerFeet);
                reloaded.Publish();

                Assert.Equal(0, reloaded.Combat.ActiveRagdollCount);
                Assert.Equal(0, reloaded.Combat.TotalRagdollsSpawned);
                Assert.False(reloaded.Combat.IsDynamicsStepping);
            });
        }
        finally
        {
            host.Call(_ =>
            {
                reloaded?.Dispose();
                scene?.Dispose();
            });
        }
    }

    [Fact]
    public void Steady_state_combat_and_settled_ragdolls_allocate_zero_bytes()
    {
        using EngineTestHost host = Loaded.Host();
        VillageScene? scene = null;
        try
        {
            scene = host.Call(engine =>
            {
                VillageScene s = new(new Making(engine, new PlayTime()), new HomelyRules(), raiders: 6);
                s.Look(-Vector3.UnitZ);
                s.Publish();
                return s;
            });

            // Warm up combat, spawn a ragdoll + dropped sword, and settle it.
            for (int i = 0; i < 6; i++)
            {
                host.Call(_ =>
                {
                    scene.Step(Dt, scene.PlayerFeet);
                    scene.Publish();
                });
            }

            ActorId victim = default;
            host.Call(_ =>
            {
                victim = scene.Village.Raiders.First();
                scene.Village.Harm.Hurt(victim, new Blow(200, "sword", scene.Village.Guard));
                scene.Step(Dt, scene.PlayerFeet);
                scene.Publish();
            });

            for (int i = 0; i < 600; i++)
            {
                bool settled = host.Call(_ =>
                {
                    scene.Step(Dt, scene.PlayerFeet);
                    scene.Publish();
                    return scene.Combat.ActiveRagdollCount > 0 && !scene.Combat.IsDynamicsStepping;
                });
                if (settled) break;
            }

            // Prove strictly 0 bytes/frame for steady-state VillageCombat operations (Step, DrawDroppedWeapons, PruneRemoved, ReadPose).
            host.Call(engine =>
            {
                Assert.True(scene.Combat.TryGetRagdoll(victim, out HumanoidRagdoll ragdoll));
                Assert.True(ragdoll.IsResting);
                Assert.False(scene.Combat.IsDynamicsStepping);

                // Warm up JIT paths.
                for (int i = 0; i < 16; i++)
                {
                    scene.Combat.Step();
                    scene.Combat.PruneRemoved();
                    ragdoll.ReadPose(engine.Dynamics);
                }

                Memory.None(() =>
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < 120; i++)
                    {
                        scene.Combat.Step();
                        scene.Combat.PruneRemoved();
                        ragdoll.ReadPose(engine.Dynamics);
                    }
                    return GC.GetAllocatedBytesForCurrentThread() - before;
                });
            });
        }
        finally
        {
            host.Call(_ => scene?.Dispose());
        }
    }

    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static bool IsFinite(Quaternion q) =>
        float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W);
}
