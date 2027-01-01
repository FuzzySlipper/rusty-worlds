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
    private const ulong FirstBody = 100_000;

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
            // Single live publish on Call 1 (one Step so raiders enter Roster.Here, then Publish once; no extra warmup frames).
            scene = host.Call(engine =>
            {
                VillageScene s = new(new Making(engine, new PlayTime()), new HomelyRules(), raiders: 6);
                s.Look(-Vector3.UnitZ);
                s.Step(Dt, s.PlayerFeet);
                s.Publish();
                return s;
            });

            ActorId victim = default;
            Vector3 strikeDirection = Vector3.Zero;
            Vector3 victimDeathFeet = Vector3.Zero;
            Vector3 initialPelvis = Vector3.Zero;
            Transform initialDroppedSword = default;

            // Call 2 immediately after a single live publish: land lethal blow -> must spawn ragdoll and drop sword once.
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

                Assert.Equal(1, scene.Combat.TotalRagdollsSpawned);
                Assert.True(scene.Combat.TryGetRagdoll(victim, out HumanoidRagdoll ragdoll), "Expected live HumanoidRagdoll to spawn after a single live publish.");
                Assert.False(ragdoll.IsDisposed);
                Assert.True(scene.Combat.IsDynamicsStepping, "Expected DynamicsWorld to step while ragdoll is active.");
                initialPelvis = ragdoll.RootPosition;
                Assert.InRange(initialPelvis.Y, 0.55f, 1.35f);

                Assert.True(scene.Combat.TryGetDroppedWeapon(victim, out initialDroppedSword, out Weapon weapon), "Expected dead raider's sword to drop onto the village ground.");
                Assert.Same(Weapon.Sword, weapon);
                Assert.InRange(initialDroppedSword.Translation.Y, 0.01f, 0.06f);
                Vector3 droppedShaft = Vector3.Transform(Vector3.UnitY, initialDroppedSword.Rotation);
                Assert.True(MathF.Abs(droppedShaft.Y) < 0.01f, $"Expected dropped sword to lie flat on ground, got shaft.Y={droppedShaft.Y}");
                float horizDist = Vector2.Distance(new(initialDroppedSword.Translation.X, initialDroppedSword.Translation.Z), new(victimDeathFeet.X, victimDeathFeet.Z));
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

            // Regression (R13433-1): walk to the far moor so the village unloads and disposes the ragdoll, then return
            // to the retained corpse across multiple Engine calls — must NEVER respawn a ragdoll or relocate the sword.
            for (int i = 0; i < 3; i++)
            {
                host.Call(_ =>
                {
                    scene.Step(Dt, VillagePlay.FarMoor);
                    scene.Publish();
                });
            }

            host.Call(_ =>
            {
                Assert.Equal(Presence.Away, scene.Village.Roster.PresenceOf(victim));
                Assert.Equal(0, scene.Combat.ActiveRagdollCount);
                Assert.False(scene.Combat.IsDynamicsStepping);
            });

            for (int i = 0; i < 4; i++)
            {
                host.Call(_ =>
                {
                    scene.Step(Dt, VillagePlay.Street);
                    scene.Publish();
                });
            }

            host.Call(engine =>
            {
                Assert.NotEqual(Presence.Away, scene.Village.Roster.PresenceOf(victim));
                Assert.Equal(Fate.Dead, scene.Village.Ledger.FateOf(victim));
                Assert.Equal(1, scene.Combat.TotalRagdollsSpawned);
                Assert.Equal(0, scene.Combat.ActiveRagdollCount);
                Assert.False(scene.Combat.TryGetRagdoll(victim, out _));
                Assert.False(scene.Combat.IsDynamicsStepping);
                Assert.True(scene.Combat.TryGetDroppedWeapon(victim, out Transform afterReturn, out _));
                Assert.Equal(initialDroppedSword, afterReturn);
            });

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
                s.Step(Dt, s.PlayerFeet);
                s.Publish();
                return s;
            });

            // Phase 1: Warm up live presentation with advancing time and held swords + active combo swings, then measure 0 B/frame.
            ActorId guard = default;
            ActorId[] raiders = [];
            string guardName = "";
            string[] raiderNames = [];
            Standing guardStanding = default;
            Standing[] raiderStandings = [];

            host.Call(_ =>
            {
                guard = scene.Village.Guard;
                raiders = [.. scene.Village.Raiders];
                guardName = scene.Village.NameOf(guard);
                raiderNames = [.. raiders.Select(scene.Village.NameOf)];
                guardStanding = scene.Village.Roster.StandingOf(guard);
                raiderStandings = [.. raiders.Select(scene.Village.Roster.StandingOf)];

                // Warm up all bodies, sword GLB, grips, and BoxWorld dictionaries before measuring.
                for (int i = 0; i < 16; i++)
                    PublishAlivePresentationFrame(scene, guard, guardName, guardStanding, raiders, raiderNames, raiderStandings, i);

                double playedBefore = scene.Village.Hours.Clock.Played;
                Memory.None(() =>
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < 60; i++)
                        PublishAlivePresentationFrame(scene, guard, guardName, guardStanding, raiders, raiderNames, raiderStandings, i);
                    return GC.GetAllocatedBytesForCurrentThread() - before;
                });
                Assert.True(scene.Village.Hours.Clock.Played > playedBefore + 0.5, "Measured loop must advance Clock.Played so VillageCombat.Step processes dt > 0.");
            });

            // Phase 2: Kill a raider on the next host call, settle the live ragdoll + visible dropped sword, then measure
            // advancing frames driving alive held-sword fighters + settled ragdoll corpse + dropped sword + ReadPose.
            ActorId victim = raiders[0];
            string victimName = raiderNames[0];
            Standing victimStanding = default;

            host.Call(_ =>
            {
                scene.Village.Harm.Hurt(victim, new Blow(200, "sword", guard));
                scene.Step(Dt, scene.PlayerFeet);
                scene.Publish();
                victimStanding = scene.Village.Roster.StandingOf(victim);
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

            host.Call(engine =>
            {
                Assert.True(scene.Combat.TryGetRagdoll(victim, out HumanoidRagdoll ragdoll));
                Assert.True(ragdoll.IsResting);
                Assert.False(scene.Combat.IsDynamicsStepping);
                Assert.True(scene.Combat.DroppedWeaponCount >= 1);

                guardStanding = scene.Village.Roster.StandingOf(guard);
                victimStanding = scene.Village.Roster.StandingOf(victim);
                ActorId[] aliveRaiders = [.. raiders.Where(r => r != victim && scene.Village.Ledger.FateOf(r) == Fate.Alive)];
                string[] aliveNames = [.. aliveRaiders.Select(scene.Village.NameOf)];
                Standing[] aliveStandings = [.. aliveRaiders.Select(scene.Village.Roster.StandingOf)];

                for (int i = 0; i < 16; i++)
                    PublishSettledPresentationFrame(scene, engine.Dynamics, victim, victimName, victimStanding, ragdoll, aliveRaiders, aliveNames, aliveStandings, i);

                double playedBefore = scene.Village.Hours.Clock.Played;
                Memory.None(() =>
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < 60; i++)
                        PublishSettledPresentationFrame(scene, engine.Dynamics, victim, victimName, victimStanding, ragdoll, aliveRaiders, aliveNames, aliveStandings, i);
                    return GC.GetAllocatedBytesForCurrentThread() - before;
                });
                Assert.True(scene.Village.Hours.Clock.Played > playedBefore + 0.5, "Settled measured loop must advance Clock.Played so VillageCombat.Step processes dt > 0.");
            });
        }
        finally
        {
            host.Call(_ => scene?.Dispose());
        }
    }

    private static void PublishAlivePresentationFrame(
        VillageScene scene,
        ActorId guard,
        string guardName,
        in Standing guardStanding,
        ActorId[] raiders,
        string[] raiderNames,
        Standing[] raiderStandings,
        int frame)
    {
        scene.Village.Hours.Clock.Step(Dt);
        scene.Combat.Step();
        double now = scene.Village.Hours.Clock.Played;
        scene.Bodies.SeenFrom = scene.PlayerFeet;

        Blowing? guardBlow = new(Move.StrikesRight, (frame % 36) * Dt, 0.25f, 0.35f);
        ulong guardBody = FirstBody + guard.Value;
        if (scene.Bodies.Show(guardBody, guardName, guardBlow.Value.Move, guardStanding.Feet, guardStanding.Yaw, now, into: guardBlow.Value.Along))
            scene.Combat.ShowAlive(guard, guardBody, guardName, Weapon.Sword, in guardBlow);

        for (int r = 0; r < raiders.Length; r++)
        {
            ActorId raider = raiders[r];
            ulong bodyId = FirstBody + raider.Value;
            Blowing? blow = r == 0 ? new(Move.StrikesAbove, (frame % 36) * Dt, 0.25f, 0.35f) : null;
            if (scene.Bodies.Show(bodyId, raiderNames[r], blow?.Move ?? Move.Stand, raiderStandings[r].Feet, raiderStandings[r].Yaw, now, into: blow?.Along))
                scene.Combat.ShowAlive(raider, bodyId, raiderNames[r], Weapon.Sword, in blow);
        }

        scene.Combat.DrawDroppedWeapons();
        scene.Combat.PruneRemoved();
        scene.World.Publish();
    }

    private static void PublishSettledPresentationFrame(
        VillageScene scene,
        IDynamicsService dynamics,
        ActorId victim,
        string victimName,
        in Standing victimStanding,
        HumanoidRagdoll ragdoll,
        ActorId[] aliveRaiders,
        string[] aliveNames,
        Standing[] aliveStandings,
        int frame)
    {
        scene.Village.Hours.Clock.Step(Dt);
        scene.Combat.Step();
        double now = scene.Village.Hours.Clock.Played;
        scene.Bodies.SeenFrom = scene.PlayerFeet;

        ulong victimBody = FirstBody + victim.Value;
        scene.Combat.TryShowDead(victim, victimBody, victimName, in victimStanding);
        ragdoll.ReadPose(dynamics);

        for (int r = 0; r < aliveRaiders.Length; r++)
        {
            ActorId raider = aliveRaiders[r];
            ulong bodyId = FirstBody + raider.Value;
            Blowing? blow = r == 0 ? new(Move.Stabs, (frame % 36) * Dt, 0.25f, 0.35f) : null;
            if (scene.Bodies.Show(bodyId, aliveNames[r], blow?.Move ?? Move.Stand, aliveStandings[r].Feet, aliveStandings[r].Yaw, now, into: blow?.Along))
                scene.Combat.ShowAlive(raider, bodyId, aliveNames[r], Weapon.Sword, in blow);
        }

        scene.Combat.DrawDroppedWeapons();
        scene.Combat.PruneRemoved();
        scene.World.Publish();
    }

    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static bool IsFinite(Quaternion q) =>
        float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W);
}
