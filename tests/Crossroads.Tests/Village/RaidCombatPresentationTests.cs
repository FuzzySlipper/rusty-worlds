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
                            Assert.True(clip is "Flinch" or "Stagger" or "Stagger-Left" or "Stagger-Right", $"Unexpected hit reaction clip '{clip}'.");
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
            host.Call(engine =>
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

            // Step physics across frames until victim's ragdoll (and any other live raid ragdolls) settle to IsResting == true.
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
                    if (step >= 30 && ragdoll.IsResting && !scene.Combat.IsDynamicsStepping)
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
            Assert.True(restedStep >= 0, "Expected ragdoll(s) to settle to IsResting == true within 600 steps.");
            Assert.False(scene.Combat.IsDynamicsStepping, "Expected DynamicsWorld stepping to pause once all ragdolls are resting.");

            // Ground collision caught the falling body cleanly and strike impulse moved it along the strike vector.
            Assert.True(finalPelvis.Y < initialPelvis.Y - 0.30f, $"Expected pelvis to collapse to ground: initialY={initialPelvis.Y:F3}, finalY={finalPelvis.Y:F3}");
            Assert.True(finalPelvis.Y > -0.15f, $"Expected Village ground collision to catch pelvis above y=-0.15: finalY={finalPelvis.Y:F3}");
            float alongStrike = Vector3.Dot((finalPelvis - initialPelvis) with { Y = 0f }, strikeDirection);
            Assert.True(alongStrike > 0.15f, $"Expected directional strike impulse to knock pelvis along strike direction: alongStrike={alongStrike:F3}m");

            int spawnedBeforeDeparture = scene.Combat.TotalRagdollsSpawned;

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
                Assert.Equal(spawnedBeforeDeparture, scene.Combat.TotalRagdollsSpawned);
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
            scene.Combat.ShowAlive(guard, guardBody, guardName, Weapon.Sword, in guardBlow, inCombat: true);

        for (int r = 0; r < raiders.Length; r++)
        {
            ActorId raider = raiders[r];
            ulong bodyId = FirstBody + raider.Value;
            Blowing? blow = r == 0 ? new(Move.StrikesAbove, (frame % 36) * Dt, 0.25f, 0.35f) : null;
            if (scene.Bodies.Show(bodyId, raiderNames[r], blow?.Move ?? Move.Ready, raiderStandings[r].Feet, raiderStandings[r].Yaw, now, into: blow?.Along))
                scene.Combat.ShowAlive(raider, bodyId, raiderNames[r], Weapon.Sword, in blow, inCombat: true);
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
            if (scene.Bodies.Show(bodyId, aliveNames[r], blow?.Move ?? Move.Ready, aliveStandings[r].Feet, aliveStandings[r].Yaw, now, into: blow?.Along))
                scene.Combat.ShowAlive(raider, bodyId, aliveNames[r], Weapon.Sword, in blow, inCombat: true);
        }

        scene.Combat.DrawDroppedWeapons();
        scene.Combat.PruneRemoved();
        scene.World.Publish();
    }

    [Fact]
    public void Robber_flinches_from_blow_side_and_leaves_cudgel_on_ground_when_killed()
    {
        using EngineTestHost host = Loaded.Host();
        VillageScene? scene = null;
        try
        {
            Vector3 campApproach = RobberOnTheMoor.Camp + new Vector3(0, 0, 2.5f);
            scene = host.Call(engine =>
            {
                VillageScene s = new(new Making(engine, new PlayTime()), new HomelyRules(), robbers: true);
                s.Look(-Vector3.UnitZ);
                s.Step(Dt, campApproach);
                s.Publish();
                return s;
            });

            ActorId robber = default;
            host.Call(engine =>
            {
                // Advance briefly so the robber spawns and publishes on the moor.
                for (int i = 0; i < 6; i++)
                {
                    scene.Step(Dt, campApproach);
                    scene.Publish();
                }
                robber = scene.Village.Of("robber-1");
                Assert.NotEqual(Presence.Away, scene.Village.Roster.PresenceOf(robber));
                Standing rs = scene.Village.Roster.StandingOf(robber);
                Vector3 right = new(MathF.Cos(rs.Yaw), 0f, MathF.Sin(rs.Yaw));

                // Strike from the robber's right side -> knockback pushes left -> Stagger-Left.
                Vector3 fromRight = rs.Feet + right * 1.4f;
                scene.Step(Dt, fromRight);
                scene.Village.Harm.Hurt(robber, new Blow(4, "sword", scene.Village.Player));
                scene.Step(Dt, fromRight);
                scene.Publish();
                Assert.True(scene.Combat.TryGetReaction(robber, out string leftClip, out _), "Expected robber to flinch on side hit.");
                Assert.Equal("Stagger-Left", leftClip);

                // Strike from the robber's current left side -> knockback pushes right -> Stagger-Right.
                rs = scene.Village.Roster.StandingOf(robber);
                right = new(MathF.Cos(rs.Yaw), 0f, MathF.Sin(rs.Yaw));
                Vector3 fromLeft = rs.Feet - right * 1.4f;
                scene.Step(Dt, fromLeft);
                scene.Village.Harm.Hurt(robber, new Blow(4, "sword", scene.Village.Player));
                scene.Step(Dt, fromLeft);
                scene.Publish();
                Assert.True(scene.Combat.TryGetReaction(robber, out string rightClip, out _), "Expected robber to flinch on opposite side hit.");
                Assert.Equal("Stagger-Right", rightClip);

                // Kill the robber -> cudgel stays resting flat on the moor ground beside him.
                scene.Village.Harm.Hurt(robber, new Blow(200, "sword", scene.Village.Player));
                Assert.Equal(Fate.Dead, scene.Village.Ledger.FateOf(robber));
                scene.Step(Dt, fromLeft);
                scene.Publish();

                Assert.True(scene.Combat.TryGetDroppedWeapon(robber, out Transform drop, out Weapon dropped), "Expected fallen robber's cudgel to stay on the ground.");
                Assert.Same(Weapon.Cudgel, dropped);
                Assert.InRange(drop.Translation.Y, rs.Feet.Y + 0.01f, rs.Feet.Y + 0.06f);
                Assert.True(Vector2.Distance(new(drop.Translation.X, drop.Translation.Z), new(rs.Feet.X, rs.Feet.Z)) < 1.5f);
            });
        }
        finally
        {
            host.Call(_ => scene?.Dispose());
        }
    }

    [Fact]
    public void Self_defense_fighter_flinches_from_blow_side_drops_weapon_when_downed_and_reclaims_it_when_up()
    {
        using EngineTestHost host = Loaded.Host();
        VillageScene? scene = null;
        try
        {
            scene = host.Call(engine =>
            {
                VillageScene s = new(new Making(engine, new PlayTime()), new HomelyRules());
                s.Look(-Vector3.UnitZ);
                s.Step(Dt, s.PlayerFeet);
                s.Publish();
                return s;
            });

            host.Call(engine =>
            {
                ActorId guard = scene.Village.Guard;
                Standing gs = scene.Village.Roster.StandingOf(guard);
                Vector3 nearGuard = gs.Feet + new Vector3(1.2f, 0f, 0f);
                for (int i = 0; i < 4; i++)
                {
                    scene.Step(Dt, nearGuard);
                    scene.Publish();
                }

                // Provoke guard into self-defense with a side blow -> directional flinch + guard draws Sword.
                gs = scene.Village.Roster.StandingOf(guard);
                Vector3 right = new(MathF.Cos(gs.Yaw), 0f, MathF.Sin(gs.Yaw));
                Vector3 fromLeft = gs.Feet - right * 1.2f;
                scene.Step(Dt, fromLeft);
                scene.Village.Harm.Hurt(guard, new Blow(5, "sword", scene.Village.Player));
                scene.Step(Dt, fromLeft);
                scene.Publish();

                Assert.True(scene.Combat.TryGetReaction(guard, out string clip, out _), "Expected self-defense guard to flinch when struck.");
                Assert.Equal("Stagger-Right", clip);
                Assert.True(scene.Combat.TryGetHeldProp(guard, out HeldProp held) && held.IsHeld, "Expected self-defense guard to draw sword.");

                // Knock the guard down (HomelyRules -> Fate.Down, NOT Fate.Dead!) -> sword must drop & stay on the ground!
                scene.Village.Harm.Hurt(guard, new Blow(200, "sword", scene.Village.Player));
                Assert.Equal(Fate.Down, scene.Village.Ledger.FateOf(guard));
                scene.Step(Dt, fromLeft);
                scene.Publish();

                Assert.True(scene.Combat.TryGetDroppedWeapon(guard, out Transform drop, out Weapon dropped), "Expected downed self-defense guard's sword to stay on the ground instead of vanishing.");
                Assert.Same(Weapon.Sword, dropped);
                Assert.InRange(drop.Translation.Y, gs.Feet.Y + 0.01f, gs.Feet.Y + 0.06f);
                Assert.Equal(1, scene.Combat.DroppedWeaponCount);

                // Persists across subsequent frames while downed.
                for (int i = 0; i < 10; i++)
                {
                    scene.Step(Dt, fromLeft);
                    scene.Publish();
                }
                Assert.True(scene.Combat.TryGetDroppedWeapon(guard, out Transform laterDrop, out _));
                Assert.Equal(drop, laterDrop);

                // Once helped back up (Fate.Alive), guard reclaims weapon, ragdoll is cleanly disposed, and ground drop clears.
                scene.Village.Harm.Heal(guard, 200, "help");
                Assert.Equal(Fate.Alive, scene.Village.Ledger.FateOf(guard));
                scene.Step(Dt, fromLeft);
                scene.Publish();
                Assert.Equal(0, scene.Combat.DroppedWeaponCount);
                Assert.False(scene.Combat.TryGetDroppedWeapon(guard, out _, out _));
                Assert.False(scene.Combat.TryGetRagdoll(guard, out _));
            });
        }
        finally
        {
            host.Call(_ => scene?.Dispose());
        }
    }

    [Fact]
    public void Downed_guard_and_villager_spawn_ragdolls_drop_to_ground_and_recover_cleanly_to_standing()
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
                s.Step(Dt, s.PlayerFeet);
                s.Publish();
                return s;
            });

            ActorId guard = default;
            ActorId villager = default;
            HumanoidRagdoll? guardRagdoll = null;
            HumanoidRagdoll? villagerRagdoll = null;
            AnimationInstance? preRecoveryInstance = null;
            Vector3 initialGuardPelvis = Vector3.Zero;
            Vector3 initialGuardHead = Vector3.Zero;
            Vector3 initialVillagerPelvis = Vector3.Zero;

            // Call 2: knock down both the guard and a villager (HomelyRules -> Fate.Down, NOT Fate.Dead!).
            host.Call(engine =>
            {
                guard = scene.Village.Guard;
                villager = scene.Village.Of("folk-1");
                ActorId raider = scene.Village.Raiders.First();

                scene.Village.Harm.Hurt(guard, new Blow(200, "sword", raider));
                scene.Village.Harm.Hurt(villager, new Blow(200, "sword", raider));
                Assert.Equal(Fate.Down, scene.Village.Ledger.FateOf(guard));
                Assert.Equal(Fate.Down, scene.Village.Ledger.FateOf(villager));

                scene.Step(Dt, scene.PlayerFeet);
                scene.Publish();

                Assert.True(scene.Combat.TryGetRagdoll(guard, out guardRagdoll), "Expected downed guard (Fate.Down) to spawn a live HumanoidRagdoll.");
                Assert.True(scene.Combat.TryGetRagdoll(villager, out villagerRagdoll), "Expected downed villager (Fate.Down) to spawn a live HumanoidRagdoll.");
                Assert.False(guardRagdoll.IsDisposed);
                Assert.False(villagerRagdoll.IsDisposed);
                Assert.True(scene.Combat.TryGetDroppedWeapon(guard, out _, out Weapon dropped) && ReferenceEquals(dropped, Weapon.Sword));

                preRecoveryInstance = scene.Bodies.MoverOf(FirstBody + guard.Value);
                Assert.NotNull(preRecoveryInstance);

                initialGuardPelvis = guardRagdoll.RootPosition;
                initialGuardHead = guardRagdoll.PoseOf(RagdollRegion.Head).Translation;
                initialVillagerPelvis = villagerRagdoll.RootPosition;
                Assert.InRange(initialGuardPelvis.Y, 0.55f, 1.35f);
                Assert.InRange(initialGuardHead.Y, 1.20f, 1.95f);
                Assert.InRange(initialVillagerPelvis.Y, 0.55f, 1.35f);
            });

            // Step across multiple Engine ticks and verify both pelvis and head visibly drop onto the ground.
            bool guardMoved = false;
            bool villagerMoved = false;
            Vector3 finalGuardPelvis = Vector3.Zero;
            Vector3 finalGuardHead = Vector3.Zero;
            Vector3 finalVillagerPelvis = Vector3.Zero;

            for (int step = 0; step < 300; step++)
            {
                bool settled = host.Call(_ =>
                {
                    scene.Step(Dt, scene.PlayerFeet);
                    scene.Publish();

                    Assert.True(scene.Combat.TryGetRagdoll(guard, out HumanoidRagdoll gr));
                    Assert.True(scene.Combat.TryGetRagdoll(villager, out HumanoidRagdoll vr));
                    if (Vector3.Distance(gr.RootPosition, initialGuardPelvis) > 0.15f) guardMoved = true;
                    if (Vector3.Distance(vr.RootPosition, initialVillagerPelvis) > 0.15f) villagerMoved = true;

                    if (step >= 45 && gr.IsResting && vr.IsResting)
                    {
                        finalGuardPelvis = gr.RootPosition;
                        finalGuardHead = gr.PoseOf(RagdollRegion.Head).Translation;
                        finalVillagerPelvis = vr.RootPosition;
                        return true;
                    }
                    return false;
                });
                if (settled) break;
            }

            Assert.True(guardMoved, "Expected Fate.Down guard ragdoll to physically move while collapsing.");
            Assert.True(villagerMoved, "Expected Fate.Down villager ragdoll to physically move while collapsing.");
            Assert.True(finalGuardPelvis.Y < initialGuardPelvis.Y - 0.30f, $"Expected downed guard pelvis to drop to ground: initialY={initialGuardPelvis.Y:F3}, finalY={finalGuardPelvis.Y:F3}");
            Assert.True(finalGuardHead.Y < initialGuardHead.Y - 0.60f, $"Expected downed guard head to drop to ground: initialY={initialGuardHead.Y:F3}, finalY={finalGuardHead.Y:F3}");
            Assert.True(finalGuardPelvis.Y > -0.15f, $"Expected ground collision to catch downed guard pelvis: finalY={finalGuardPelvis.Y:F3}");
            Assert.True(finalVillagerPelvis.Y < initialVillagerPelvis.Y - 0.30f, $"Expected downed villager pelvis to drop to ground: initialY={initialVillagerPelvis.Y:F3}, finalY={finalVillagerPelvis.Y:F3}");
            Assert.True(finalVillagerPelvis.Y > -0.15f, $"Expected ground collision to catch downed villager pelvis: finalY={finalVillagerPelvis.Y:F3}");

            // Cold-loaded Fate.Down actors from a save must rest cleanly in Move.Lie without spawning ragdolls.
            Func<Making, IScene> kept = host.Call(_ => scene.Kept());
            host.Call(engine =>
            {
                reloaded = (VillageScene)kept(new Making(engine, new PlayTime()));
                reloaded.Look(-Vector3.UnitZ);
                reloaded.Step(Dt, reloaded.PlayerFeet);
                reloaded.Publish();
                Assert.Equal(0, reloaded.Combat.TotalRagdollsSpawned);
                Assert.Equal(0, reloaded.Combat.ActiveRagdollCount);
                reloaded.Dispose();
                reloaded = null;
            });

            // Recover the downed guard (Fate.Down -> Fate.Alive): ragdoll must dispose, Bodies must reset
            // AnimationInstance cleanly, and the guard must resume animated standing (head back upright).
            host.Call(engine =>
            {
                scene.Village.Harm.Heal(guard, 200, "help");
                Assert.Equal(Fate.Alive, scene.Village.Ledger.FateOf(guard));
                scene.Step(Dt, scene.PlayerFeet);
                scene.Publish();

                Assert.True(guardRagdoll!.IsDisposed, "Expected recovered guard's ragdoll to be disposed.");
                Assert.False(scene.Combat.TryGetRagdoll(guard, out _));
                Assert.False(scene.Combat.TryGetDroppedWeapon(guard, out _, out _));

                AnimationInstance? postRecoveryInstance = scene.Bodies.MoverOf(FirstBody + guard.Value);
                Assert.NotNull(postRecoveryInstance);
                Assert.NotSame(preRecoveryInstance, postRecoveryInstance);
            });

            // Next Engine tick: fresh AnimationInstance evaluates a real upright standing/combat pose.
            host.Call(engine =>
            {
                scene.Step(Dt, scene.PlayerFeet);
                scene.Publish();
                AnimationInstance? live = scene.Bodies.MoverOf(FirstBody + guard.Value);
                Assert.NotNull(live);
                ReadOnlySpan<JointPose> joints = engine.Animation.ReadJointPose(live!).Joints.Span;
                Assert.True(joints.Length > 0, "Expected recovered guard's fresh AnimationInstance to evaluate live joints.");
                float maxJointY = 0f;
                for (int j = 0; j < joints.Length; j++)
                    if (joints[j].World.Translation.Y > maxJointY) maxJointY = joints[j].World.Translation.Y;
                Assert.True(maxJointY > 1.35f, $"Expected recovered guard to stand upright again, got maxJointY={maxJointY:F3}");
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
    public void Active_raid_fighters_hold_combat_ready_stance_between_swings()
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

            int readyObservations = 0;
            int swingObservations = 0;

            for (int frame = 0; frame < 90; frame++)
            {
                host.Call(_ =>
                {
                    scene.Look(-Vector3.UnitZ);
                    scene.Step(Dt, scene.PlayerFeet);
                    scene.Publish();

                    foreach (ActorId who in scene.Village.Roster.Here)
                    {
                        if (who == scene.Village.Player) continue;
                        if (scene.Village.Ledger.FateOf(who) != Fate.Alive) continue;
                        if (!scene.Village.Roster.TryGet(who, out Rusty.Engine.Entities.Actor? actor)) continue;

                        string kind = actor.Get<Crossroads.Village.Trade>().Kind;
                        actor.TryGet(out IMind? mind);
                        Doing doing = actor.Get<Doing>();
                        bool fighting = doing.Now == Stance.Striking
                            || mind is Townsperson { Fights: true } or Follower { Fights: true } or Hunter { Fights: true }
                            || kind is "raider" or "guard";

                        if (!fighting) continue;
                        Move? current = scene.Bodies.CurrentMoveOf(FirstBody + who.Value);
                        Assert.NotNull(current);
                        bool isCombatMove = current is Move.Ready or Move.Guards || Weapon.IsBlow(current.Value);
                        Assert.True(isCombatMove, $"Expected actively fighting {scene.Village.NameOf(who)} to hold Move.Ready or a blow, not {current}.");
                        if (current == Move.Ready) readyObservations++;
                        else if (Weapon.IsBlow(current.Value)) swingObservations++;
                    }
                });
            }

            Assert.True(readyObservations > 0, "Expected engaged raid fighters to hold Move.Ready between swings.");
            Assert.True(swingObservations > 0, "Expected engaged raid fighters to execute combat swings.");
        }
        finally
        {
            host.Call(_ => scene?.Dispose());
        }
    }

    [Fact]
    public void Far_lod_raider_still_spawns_and_settles_ragdoll_on_lethal_blow()
    {
        using EngineTestHost host = Loaded.Host();
        VillageScene? scene = null;
        try
        {
            // PlayerStart is at (1.5, 0, 20); place viewer at z = 25 so gate raiders (~z = 1..3) are > 22 m away (Far LOD!).
            Vector3 farViewer = new(1.5f, 1.6f, 25f);
            scene = host.Call(engine =>
            {
                VillageScene s = new(new Making(engine, new PlayTime()), new HomelyRules(), raiders: 6);
                s.SeenFrom(farViewer);
                s.Look(-Vector3.UnitZ);
                s.Step(Dt, s.PlayerFeet);
                s.Publish();
                return s;
            });

            ActorId victim = default;
            Vector3 initialPelvis = Vector3.Zero;

            host.Call(_ =>
            {
                victim = scene.Village.Raiders.First();
                Standing rs = scene.Village.Roster.StandingOf(victim);
                Assert.True(Vector3.Distance(rs.Feet, farViewer) > 18f, $"Expected raider beyond Far LOD (18 m), got {Vector3.Distance(rs.Feet, farViewer):F2} m.");

                scene.Village.Harm.Hurt(victim, new Blow(200, "sword", scene.Village.Guard));
                Assert.Equal(Fate.Dead, scene.Village.Ledger.FateOf(victim));

                scene.SeenFrom(farViewer);
                scene.Step(Dt, scene.PlayerFeet);
                scene.Publish();

                Assert.True(scene.Combat.TryGetRagdoll(victim, out HumanoidRagdoll ragdoll), "Expected Far-LOD raider to spawn a live HumanoidRagdoll cleanly.");
                initialPelvis = ragdoll.RootPosition;
                Assert.InRange(initialPelvis.Y, 0.55f, 1.35f);
            });

            Vector3 finalPelvis = Vector3.Zero;
            for (int step = 0; step < 300; step++)
            {
                bool done = host.Call(_ =>
                {
                    scene.SeenFrom(farViewer);
                    scene.Step(Dt, scene.PlayerFeet);
                    scene.Publish();
                    Assert.True(scene.Combat.TryGetRagdoll(victim, out HumanoidRagdoll ragdoll));
                    if (step >= 30 && ragdoll.IsResting)
                    {
                        finalPelvis = ragdoll.RootPosition;
                        return true;
                    }
                    return false;
                });
                if (done) break;
            }

            Assert.True(finalPelvis.Y < initialPelvis.Y - 0.30f, $"Expected Far-LOD ragdoll pelvis to drop to ground: initialY={initialPelvis.Y:F3}, finalY={finalPelvis.Y:F3}");
            Assert.True(finalPelvis.Y > -0.15f, $"Expected ground collision to catch Far-LOD ragdoll pelvis: finalY={finalPelvis.Y:F3}");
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
