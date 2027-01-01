using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.FieldOfWar;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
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
                // Contested tiny budget (5): Tier 1 (immediate exposed melee threats within 18 m) must win ahead of distant gun crew & camp officers.
                scene.SetBudget(5);
                window.Update(6);
                JsonObject tight = scene.StatsJson();
                Assert.Equal(5, tight["drawnTotal"]!.GetValue<int>());
                Assert.Equal(5, tight["meleeDrawn"]!.GetValue<int>());
                Assert.Equal(0, tight["gunCrewDrawn"]!.GetValue<int>());

                // Budget 60: all exposed melee fighters AND all 5 hill gun crew at 400 m + front officers/flags stay drawn.
                scene.SetBudget(60);
                window.Update(6);

                JsonObject stats = scene.StatsJson();
                Assert.Equal(5, stats["gunCrewDrawn"]!.GetValue<int>());
                Assert.True(stats["officersAndFlagsDrawn"]!.GetValue<int>() >= 8);
                Assert.True(stats["drawnTotal"]!.GetValue<int>() <= 60);
                // Within 40 m nobody is hidden behind shoulders (exposed melee fighters stay drawn); beyond 40 m 4-body occlusion + behind/smoke/budget cull.
                Assert.True(stats["meleeDrawn"]!.GetValue<int>() >= 20);
                Assert.True(stats["culledByBehind"]!.GetValue<int>() + stats["culledBySmoke"]!.GetValue<int>() + stats["culledByBudget"]!.GetValue<int>() > 0);
            }
        });
    }

    [Fact]
    public void Relief_companies_occupy_distinct_slots_and_recount_resets_pop_suppression()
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
                // Dispatch all 10 reserve companies and advance 600 s so every relief company reaches its support-line slot.
                for (int i = 0; i < 10; i++) scene.SendRelief();
                scene.Advance(600);
                window.Update(6);

                // Verify all 5 blue and all 5 red reserve companies landed in distinct non-overlapping positions.
                BattleCast cast = new(200);
                PowderField powder = new(host.Engine);
                try
                {
                    for (int i = 0; i < 10; i++) cast.DispatchNextRelief();
                    cast.Step(600f, powder, emitParticles: false, emitSmoke: false);
                    List<BattleCast.Company> reliefs = [.. cast.Companies.Where(c => c.IsReserve)];
                    Assert.Equal(10, reliefs.Count);
                    for (int a = 0; a < reliefs.Count; a++)
                    {
                        Assert.True(reliefs[a].MarchProgress >= 0.999f);
                        for (int b = a + 1; b < reliefs.Count; b++)
                        {
                            float dist = System.Numerics.Vector3.Distance(reliefs[a].Centre, reliefs[b].Centre);
                            Assert.True(dist >= 10f, $"Relief companies {a} and {b} overlapped at {dist:F1} m.");
                        }
                    }
                }
                finally
                {
                    powder.Dispose();
                }

                // Switching field count after advancing 600 s must reset suppressPopUntil so pop-in tracking resumes after the short grace period!
                scene.SetFieldCount(400);
                scene.SetSmoke(true);
                scene.SetWind("none");
                scene.SetView("front");
                // Advance past the 0.6 s grace window, then fire two volleys in admitted Engine time so smoke naturally hides distant companies.
                window.Update(60);
                scene.FireVolley();
                window.Update(30);
                scene.FireVolley();
                window.Update(45);
                JsonObject after = scene.StatsJson();
                Assert.True(after["showHideTransitions"]!.GetValue<int>() > 0, "Pop tracking remained suppressed after Advance(600) + SetFieldCount(400).");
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
                scene.FireVolley();
                window.Update(20);

                JsonObject stats = scene.StatsJson();
                Assert.True(stats["volleys"]!.GetValue<int>() >= 4);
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

    [Fact]
    public void Near_and_mid_soldiers_attach_weapons_to_hand_r_and_drop_them_on_fall()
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
                scene.SetSmoke(false);
                scene.SetCull(false);

                window.Update(4);
                Assert.NotNull(scene.Looks);
                SoldierLooks looks = scene.Looks!;
                Assert.NotNull(scene.Renderer);
                BattleRenderer renderer = scene.Renderer!;
                BattleCast cast = scene.Cast;

                // Near (125j) and Mid125 (125j) derive MotionBankHandFrame from finger landmarks; pruned Mid22 keeps an orthonormal fallback.
                Assert.True(looks.AssetOf(BattleSide.Blue, SoldierTier.Near, RigMode.Pruned22, 0).DerivedHandFrameFromFingers);
                Assert.True(looks.AssetOf(BattleSide.Red, SoldierTier.Near, RigMode.Pruned22, 1).DerivedHandFrameFromFingers);
                Assert.True(looks.AssetOf(BattleSide.Blue, SoldierTier.Mid, RigMode.Full125, 0).DerivedHandFrameFromFingers);
                Assert.False(looks.AssetOf(BattleSide.Blue, SoldierTier.Mid, RigMode.Pruned22, 0).DerivedHandFrameFromFingers);
                Assert.InRange(looks.AssetOf(BattleSide.Blue, SoldierTier.Mid, RigMode.Pruned22, 0).RightHandFrame.ThumbSide.Length(), 0.99f, 1.01f);

                bool sawNearMusket = false, sawMidMusket = false, sawOfficerSword = false, sawFlagBearer = false, sawGunCrewRammer = false;
                foreach (string vantage in (string[])["line", "melee", "hill"])
                {
                    scene.SetView(vantage);
                    window.Update(4);

                    Dictionary<ulong, AppearanceFact> byId = new();
                    foreach (AppearanceFact fact in renderer.LastPublishedFacts)
                        byId[fact.ObjectId] = fact;

                    for (int i = 0; i < cast.Soldiers.Count; i++)
                    {
                        BattleCast.Soldier s = cast.Soldiers[i];
                        if (s.Act == SoldierAct.Fall) continue;
                        if (!renderer.IsWeaponAttachedOf(i)) continue;

                        Assert.Equal("hand_r", renderer.AttachedJointOf(i));
                        ulong bearerId = renderer.PublishedObjectIdOf(s.ObjectId);
                        ulong propId = renderer.PublishedObjectIdOf(s.Role == BattleRole.FlagBearer ? s.FlagObjectId : s.WeaponObjectId);
                        Assert.True(byId.TryGetValue(propId, out AppearanceFact propFact), $"Missing published weapon fact for soldier {i} ({s.Role})");
                        Assert.True(propFact.HasParentObject, $"Weapon for {s.Role} must be parented to bearer (not floating world pose).");
                        Assert.Equal(bearerId, propFact.ParentObjectId);

                        if (s.Role == BattleRole.GunCrew) sawGunCrewRammer = true;
                        else if (s.Role == BattleRole.Officer) sawOfficerSword = true;
                        else if (s.Role == BattleRole.FlagBearer) sawFlagBearer = true;
                        else if (vantage == "line" && s.Role == BattleRole.Rank)
                        {
                            float dist = Vector3.Distance(s.Position, scene.PlayerFeet);
                            if (dist < 30f) sawNearMusket = true;
                            else if (dist is > 55f and < 160f) sawMidMusket = true;
                        }
                    }
                }

                Assert.True(sawNearMusket, "Expected Near rank soldiers with hand_r-attached muskets.");
                Assert.True(sawMidMusket, "Expected Mid rank soldiers with hand_r-attached muskets.");
                Assert.True(sawOfficerSword, "Expected Officer with hand_r-attached sword.");
                Assert.True(sawFlagBearer, "Expected FlagBearer with hand_r-attached flag.");
                Assert.True(sawGunCrewRammer, "Expected GunCrew with hand_r-attached rammer.");

                // Verify switching to Full125 mid rig also preserves hand_r attachment cleanly.
                scene.SetRig("full125");
                scene.SetView("front");
                window.Update(3);
                Assert.True(scene.StatsJson()["heldWeaponsAttached"]!.GetValue<int>() > 100);
                scene.SetRig("pruned");

                // Advance timeline so casualties occur in both the line and melee pocket, and verify dropped weapons rest flat on the ground.
                scene.SetView("melee");
                scene.Advance(130);
                window.Update(6);

                Dictionary<ulong, AppearanceFact> afterFallById = new();
                foreach (AppearanceFact fact in renderer.LastPublishedFacts)
                    afterFallById[fact.ObjectId] = fact;

                int verifiedDropped = 0;
                for (int i = 0; i < cast.Soldiers.Count; i++)
                {
                    BattleCast.Soldier s = cast.Soldiers[i];
                    if (s.Act != SoldierAct.Fall || !renderer.IsWeaponDroppedOf(i)) continue;

                    Assert.False(renderer.IsWeaponAttachedOf(i));
                    ulong propId = renderer.PublishedObjectIdOf(s.Role == BattleRole.FlagBearer ? s.FlagObjectId : s.WeaponObjectId);
                    Assert.True(afterFallById.TryGetValue(propId, out AppearanceFact droppedFact));
                    Assert.False(droppedFact.HasParentObject, "Dropped weapon on fallen soldier must be detached from hand.");
                    float groundY = FieldLand.MeshHeight(droppedFact.Transform.Translation.X, droppedFact.Transform.Translation.Z);
                    Assert.InRange(droppedFact.Transform.Translation.Y - groundY, 0.01f, 0.12f);
                    Vector3 shaftWorld = Vector3.Transform(Vector3.UnitY, droppedFact.Transform.Rotation);
                    Assert.True(MathF.Abs(shaftWorld.Y) < 0.08f, $"Expected dropped weapon lying flat on ground, got shaft.Y={shaftWorld.Y:F3}");
                    verifiedDropped++;
                }
                Assert.True(verifiedDropped >= 2, $"Expected dropped weapons on fallen Near/Mid soldiers, found {verifiedDropped}.");
                Assert.True(scene.StatsJson()["droppedWeaponsDrawn"]!.GetValue<int>() >= 2);
            }
        });
    }

    [Fact]
    public void Line_infantry_chains_load_aim_fire_recoil_and_back_to_load_via_MotionSequence()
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
                scene.SetSmoke(false);
                scene.SetCull(false);
                scene.SetView("line");
                window.Update(3);

                Assert.NotNull(scene.Renderer);
                BattleRenderer renderer = scene.Renderer!;
                BattleCast cast = scene.Cast;

                // Pick a front-rank Near blue line infantryman who stays alive throughout the first volley cycle.
                BattleCast.Soldier? tracked = null;
                for (int i = 0; i < cast.Soldiers.Count; i++)
                {
                    BattleCast.Soldier s = cast.Soldiers[i];
                    if (s.Side == BattleSide.Blue && s.Role == BattleRole.Rank && !s.IsReserve && s.FallTime > 60f
                        && Vector3.Distance(s.Position, scene.PlayerFeet) < 25f)
                    {
                        tracked = s;
                        break;
                    }
                }
                Assert.NotNull(tracked);

                List<string> transitions = [];
                string prev = "";
                // Step ~24 seconds of admitted Engine time (60 Hz => ~1,440 frames) to span a full 21 s volley cycle.
                for (int step = 0; step < 360; step++)
                {
                    window.Update(4);
                    string clip = renderer.ActiveClipOf(tracked!.Index);
                    if (clip.Length > 0 && clip != prev)
                    {
                        transitions.Add(clip);
                        prev = clip;
                    }
                }

                // Verify the soldier chained Load -> Aim -> Flinch (fire recoil) -> Load!
                int loadBeforeAim = transitions.IndexOf("Load");
                int aimIdx = loadBeforeAim >= 0 ? transitions.IndexOf("Aim", loadBeforeAim + 1) : transitions.IndexOf("Aim");
                int recoilIdx = aimIdx >= 0 ? transitions.IndexOf("Flinch", aimIdx + 1) : -1;
                int loadAfterRecoil = recoilIdx >= 0 ? transitions.IndexOf("Load", recoilIdx + 1) : -1;

                Assert.True(aimIdx >= 0 && recoilIdx > aimIdx && loadAfterRecoil > recoilIdx,
                    $"Expected Load -> Aim -> Flinch -> Load volley drill sequence, observed: [{string.Join(" -> ", transitions)}]");
            }
        });
    }

    [Fact]
    public void Near_and_mid_line_soldiers_level_muskets_horizontally_during_aim_and_fire_recoil()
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
                scene.SetSmoke(false);
                scene.SetCull(false);
                // Place camera in front of Blue Company 1 (x = 5..15.5) so Company 1 is Near (<36 m).
                scene.SetLook(18f, 38f, 10f, 42f, 1.25f);
                window.Update(4);

                Assert.NotNull(scene.Renderer);
                BattleRenderer renderer = scene.Renderer!;
                BattleCast cast = scene.Cast;

                // 1. Advance Company 1 cleanly into Aim hold (past the 0..1/3 raise phase) and verify Near-tier Aim barrels are dead horizontal!
                scene.Advance(18.0);
                window.Update(90); // 1.5 s into Aim -> solidly holding Aim at ~0.42..0.55 normalized time!

                int verifiedNearAim = 0;
                for (int i = 0; i < cast.Soldiers.Count; i++)
                {
                    BattleCast.Soldier s = cast.Soldiers[i];
                    if (s.Role != BattleRole.Rank || s.IsReserve || s.Act != SoldierAct.Aim) continue;
                    if (renderer.TierOf(i) != SoldierTier.Near || renderer.ActiveClipOf(i) != "Aim") continue;
                    if (!renderer.TryResolveAttachedWeaponWorldDirection(s, i, out Vector3 barrelDir)) continue;

                    Vector3 forward = new(MathF.Sin(s.Yaw), 0f, -MathF.Cos(s.Yaw));
                    float dotFwd = Vector3.Dot(barrelDir, forward);
                    Assert.True(MathF.Abs(barrelDir.Y) < 0.25f && dotFwd > 0.85f,
                        $"Near Aim musket not leveled horizontally: idx={i} dir={barrelDir} fwd={forward} dot={dotFwd:F3}");
                    verifiedNearAim++;
                }
                Assert.True(verifiedNearAim >= 10, $"Expected >=10 Near-tier Aim soldiers verified, got {verifiedNearAim}.");

                // 2. Step back ~55 m behind Blue Company 1 so the exact same Aiming company transitions to Mid tier (22-joint pruned)
                //    and verify Mid-tier Aim barrels are equally dead horizontal!
                scene.SetLook(12f, 97f, 12f, 42f, 1.25f);
                window.Update(4);

                int verifiedMidAim = 0;
                for (int i = 0; i < cast.Soldiers.Count; i++)
                {
                    BattleCast.Soldier s = cast.Soldiers[i];
                    if (s.Role != BattleRole.Rank || s.IsReserve || s.Act != SoldierAct.Aim) continue;
                    if (renderer.TierOf(i) != SoldierTier.Mid || renderer.ActiveClipOf(i) != "Aim") continue;
                    if (!renderer.TryResolveAttachedWeaponWorldDirection(s, i, out Vector3 barrelDir)) continue;

                    Vector3 forward = new(MathF.Sin(s.Yaw), 0f, -MathF.Cos(s.Yaw));
                    float dotFwd = Vector3.Dot(barrelDir, forward);
                    Assert.True(MathF.Abs(barrelDir.Y) < 0.25f && dotFwd > 0.85f,
                        $"Mid Aim musket not leveled horizontally: idx={i} dir={barrelDir} fwd={forward} dot={dotFwd:F3}");
                    verifiedMidAim++;
                }
                Assert.True(verifiedMidAim >= 10, $"Expected >=10 Mid-tier Aim soldiers verified, got {verifiedMidAim}.");

                // 3. Return close to Company 1, fire volley, and verify Near-tier soldiers keep barrels leveled into the muzzle flash during Flinch recoil!
                scene.SetLook(18f, 38f, 10f, 42f, 1.25f);
                window.Update(2);
                scene.FireVolley();
                window.Update(12); // 0.20 s into Flinch fire recoil (past the 0.06 s grip blend)

                int verifiedNearFireRecoil = 0;
                for (int i = 0; i < cast.Soldiers.Count; i++)
                {
                    BattleCast.Soldier s = cast.Soldiers[i];
                    if (s.Role != BattleRole.Rank || s.IsReserve || s.Act == SoldierAct.Fall) continue;
                    if (renderer.TierOf(i) != SoldierTier.Near || renderer.ActiveClipOf(i) != "Flinch") continue;
                    if (!renderer.TryResolveAttachedWeaponWorldDirection(s, i, out Vector3 barrelDir)) continue;

                    Vector3 forward = new(MathF.Sin(s.Yaw), 0f, -MathF.Cos(s.Yaw));
                    float dotFwd = Vector3.Dot(barrelDir, forward);
                    Assert.True(MathF.Abs(barrelDir.Y) < 0.35f && dotFwd > 0.80f,
                        $"Near FireRecoil (Flinch) musket pitched away from muzzle flash: idx={i} dir={barrelDir} fwd={forward} dot={dotFwd:F3}");
                    verifiedNearFireRecoil++;
                }
                Assert.True(verifiedNearFireRecoil >= 10, $"Expected >=10 Near-tier FireRecoil soldiers verified, got {verifiedNearFireRecoil}.");
            }
        });
    }

    [Fact]
    public void Melee_pocket_soldiers_cycle_combat_attacks_guards_and_hit_reactions()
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
                scene.SetSmoke(false);
                scene.SetCull(false);
                scene.SetView("melee");
                window.Update(3);

                Assert.NotNull(scene.Renderer);
                BattleRenderer renderer = scene.Renderer!;
                BattleCast cast = scene.Cast;

                List<int> meleeIndices = [];
                for (int i = 0; i < cast.Soldiers.Count; i++)
                {
                    BattleCast.Soldier s = cast.Soldiers[i];
                    if (cast.Companies[s.CompanyId].IsMelee && s.Role != BattleRole.FlagBearer)
                        meleeIndices.Add(i);
                }
                Assert.True(meleeIndices.Count >= 36);

                HashSet<string> observedClips = new(StringComparer.Ordinal);
                // Step ~8 seconds (480 frames at 60 Hz) so melee combos cycle attacks, guards, and hit reactions.
                for (int step = 0; step < 120; step++)
                {
                    window.Update(4);
                    for (int k = 0; k < meleeIndices.Count; k++)
                    {
                        string clip = renderer.ActiveClipOf(meleeIndices[k]);
                        if (clip.Length > 0) observedClips.Add(clip);
                    }
                }

                Assert.Contains("Thrust", observedClips);
                Assert.Contains("Cut-Right", observedClips);
                Assert.Contains("Cut-Above", observedClips);
                Assert.Contains("Guard", observedClips);
                Assert.Contains("Flinch", observedClips);
                Assert.True(
                    observedClips.Contains("Stagger") || observedClips.Contains("Stagger-Left") || observedClips.Contains("Stagger-Right"),
                    $"Expected Stagger reaction clips in melee pocket, observed: [{string.Join(", ", observedClips)}]");

                // Steady-state frame with no tier/visibility changes should emit zero redundant PublishChanges joint bindings.
                window.Update(2);
                Assert.Equal(0, renderer.LastPublishedJointAttachments.Length);
            }
        });
    }
}
