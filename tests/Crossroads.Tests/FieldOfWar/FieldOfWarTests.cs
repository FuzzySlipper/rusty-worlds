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
    public void Late_automatic_volley_stragglers_hold_level_aim_immediately_before_discharge()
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
                // Frame Blue East companies (Near) without calling FireVolley() manually.
                scene.SetLook(22f, 38f, 15f, 42f, 1.25f);
                window.Update(4);

                Assert.NotNull(scene.Renderer);
                BattleRenderer renderer = scene.Renderer!;
                BattleCast cast = scene.Cast;

                // Track exact time each Near/Mid rank soldier enters Aim, their barrel direction immediately prior to
                // their automatic volley 0 discharge, and verify late stragglers (aiming > 3.1 s, including soldier 102 at ~3.37 s!).
                double[] aimEnteredAt = new double[cast.Soldiers.Count];
                Array.Fill(aimEnteredAt, double.NegativeInfinity);
                Vector3[] lastAimDir = new Vector3[cast.Soldiers.Count];
                bool[] hasLastAimDir = new bool[cast.Soldiers.Count];
                int[] prevFireCount = new int[cast.Soldiers.Count];
                int lateStragglersVerified = 0;
                bool verifiedSoldier102 = false;

                // Step automatically in 1-frame (1/60 s) increments across a full 22 s volley cycle.
                for (int frame = 0; frame < 1350; frame++)
                {
                    window.Update(1);
                    double now = cast.Time;

                    for (int i = 0; i < cast.Soldiers.Count; i++)
                    {
                        BattleCast.Soldier s = cast.Soldiers[i];
                        if (s.Role != BattleRole.Rank || s.IsReserve || s.Act == SoldierAct.Fall) continue;

                        if (s.Act == SoldierAct.Aim && double.IsNegativeInfinity(aimEnteredAt[i]))
                            aimEnteredAt[i] = now;
                        else if (s.Act == SoldierAct.Load && s.FireCount == prevFireCount[i])
                            aimEnteredAt[i] = double.NegativeInfinity;

                        if (s.FireCount > prevFireCount[i])
                        {
                            double aimDuration = now - aimEnteredAt[i];
                            prevFireCount[i] = s.FireCount;

                            if (aimDuration >= 3.10 && hasLastAimDir[i])
                            {
                                Vector3 forward = new(MathF.Sin(s.Yaw), 0f, -MathF.Cos(s.Yaw));
                                Vector3 preDir = lastAimDir[i];
                                float dotFwd = Vector3.Dot(preDir, forward);
                                Assert.True(MathF.Abs(preDir.Y) < 0.25f && dotFwd > 0.85f,
                                    $"Late straggler soldier {i} lost level Aim after {aimDuration:F3} s just before automatic discharge: dir={preDir}, fwd={forward}, dot={dotFwd:F3}");
                                lateStragglersVerified++;
                                if (i == 102) verifiedSoldier102 = true;
                            }
                            aimEnteredAt[i] = double.NegativeInfinity;
                            hasLastAimDir[i] = false;
                            continue;
                        }

                        if (s.Act == SoldierAct.Aim && renderer.ActiveClipOf(i) == "Aim"
                            && renderer.TryResolveAttachedWeaponWorldDirection(s, i, out Vector3 curDir))
                        {
                            lastAimDir[i] = curDir;
                            hasLastAimDir[i] = true;
                        }
                    }
                }

                Assert.True(lateStragglersVerified >= 5,
                    $"Expected >=5 late automatic volley stragglers (>3.1 s in Aim) verified right before discharge, got {lateStragglersVerified}.");
                Assert.True(verifiedSoldier102,
                    "Expected default late-straggler soldier 102 (~3.37 s in Aim) to be verified immediately before automatic discharge.");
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

                List<int> pairedDuelists = [];
                List<int> unpairedSupports = [];
                for (int i = 0; i < cast.Soldiers.Count; i++)
                {
                    BattleCast.Soldier s = cast.Soldiers[i];
                    if (!cast.Companies[s.CompanyId].IsMelee || s.Role == BattleRole.FlagBearer) continue;

                    if (s.MeleeOpponentIndex >= 0)
                    {
                        pairedDuelists.Add(i);
                        BattleCast.Soldier opp = cast.Soldiers[s.MeleeOpponentIndex];
                        Assert.NotEqual(s.Side, opp.Side);
                        Assert.Equal(i, opp.MeleeOpponentIndex);

                        // Every paired front-line duelist must stand nearby and face their opponent directly (no 7 m cross-rank pairing!).
                        float pairDist = Vector3.Distance(s.Position, opp.Position);
                        Assert.True(pairDist <= 2.3f,
                            $"Paired melee fighters {i} and {opp.Index} are too far apart ({pairDist:F2} m).");
                        Vector3 toOpp = Vector3.Normalize(new Vector3(opp.Position.X - s.Position.X, 0f, opp.Position.Z - s.Position.Z));
                        Vector3 forward = new(MathF.Sin(s.Yaw), 0f, -MathF.Cos(s.Yaw));
                        float facingDot = Vector3.Dot(forward, toOpp);
                        Assert.True(facingDot > 0.85f,
                            $"Paired melee fighter {i} is not facing opponent {opp.Index} (dot={facingDot:F3}).");
                    }
                    else
                    {
                        unpairedSupports.Add(i);
                        Assert.True(float.IsPositiveInfinity(s.FallTime),
                            $"Unpaired rear support melee fighter {i} should not have a standalone FallTime without a facing attacker.");
                    }
                }
                Assert.Equal(14, pairedDuelists.Count); // 7 front-line pairs (2 officers + 12 front-rankers)
                Assert.Equal(24, unpairedSupports.Count); // 24 rear-rank supports

                static bool IsAttackClip(string clip) => clip is "Thrust" or "Cut-Right" or "Cut-Above";
                static bool IsReactionClip(string clip) => clip is "Flinch" or "Stagger" or "Stagger-Left" or "Stagger-Right";

                HashSet<string> observedClips = new(StringComparer.Ordinal);
                int[] prevHitCount = new int[cast.Soldiers.Count];
                for (int i = 0; i < cast.Soldiers.Count; i++) prevHitCount[i] = cast.Soldiers[i].HitReactionCount;

                int coordinatedBlocks = 0;
                int coordinatedHits = 0;

                // Step ~8 seconds in fine 2-frame (1/30 s) steps to verify nearby facing attacker/defender coordination.
                for (int step = 0; step < 240; step++)
                {
                    window.Update(2);
                    for (int k = 0; k < unpairedSupports.Count; k++)
                    {
                        int uIdx = unpairedSupports[k];
                        string uClip = renderer.ActiveClipOf(uIdx);
                        Assert.False(IsReactionClip(uClip),
                            $"Unpaired rear-rank fighter {uIdx} emitted phantom hit reaction '{uClip}' without a facing attacker.");
                    }
                    for (int k = 0; k < pairedDuelists.Count; k++)
                    {
                        int idx = pairedDuelists[k];
                        BattleCast.Soldier s = cast.Soldiers[idx];
                        BattleCast.Soldier opp = cast.Soldiers[s.MeleeOpponentIndex];
                        string clip = renderer.ActiveClipOf(idx);
                        string oppClip = renderer.ActiveClipOf(opp.Index);
                        if (clip.Length > 0) observedClips.Add(clip);

                        // Whenever a fighter begins a hit reaction, their nearby facing opponent MUST be actively attacking!
                        if (s.HitReactionCount > prevHitCount[idx])
                        {
                            prevHitCount[idx] = s.HitReactionCount;
                            float dist = Vector3.Distance(s.Position, opp.Position);
                            Assert.True(dist <= 2.3f, $"Hit reaction between distant fighters ({dist:F2} m).");
                            Assert.True(IsAttackClip(oppClip),
                                $"Melee fighter {idx} reacted ({clip}) while paired opponent {opp.Index} was in '{oppClip}' instead of an attack clip.");
                            Assert.True(IsReactionClip(clip),
                                $"Expected melee fighter {idx} to enter a hit reaction clip on connect, got '{clip}'.");
                            coordinatedHits++;
                        }

                        if (IsAttackClip(clip) && oppClip == "Guard")
                            coordinatedBlocks++;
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
                Assert.True(coordinatedHits >= 5, $"Expected >=5 coordinated front-line attack->hit-reaction exchanges, got {coordinatedHits}.");
                Assert.True(coordinatedBlocks >= 5, $"Expected >=5 coordinated front-line attack->guard exchanges, got {coordinatedBlocks}.");

                // Now advance right up to the first front-line melee casualty (Blue slot 2, FallTime = 45 s) and verify their
                // directly facing Red opponent (~1.74 m away) launches the finishing attack driving Stagger -> Fall -> Lie + dropped weapon!
                BattleCast.Soldier? firstCasualty = null;
                for (int k = 0; k < pairedDuelists.Count; k++)
                {
                    BattleCast.Soldier s = cast.Soldiers[pairedDuelists[k]];
                    if (s.Side == BattleSide.Blue && MathF.Abs(s.FallTime - 45f) < 0.5f)
                    {
                        firstCasualty = s;
                        break;
                    }
                }
                Assert.NotNull(firstCasualty);
                BattleCast.Soldier killer = cast.Soldiers[firstCasualty!.MeleeOpponentIndex];
                float casualtyPairDist = Vector3.Distance(firstCasualty.Position, killer.Position);
                Assert.True(casualtyPairDist <= 2.3f,
                    $"Finishing blow killer {killer.Index} and casualty {firstCasualty.Index} are too far apart ({casualtyPairDist:F2} m).");
                Vector3 killerToVictim = Vector3.Normalize(new Vector3(firstCasualty.Position.X - killer.Position.X, 0f, firstCasualty.Position.Z - killer.Position.Z));
                Vector3 killerFwd = new(MathF.Sin(killer.Yaw), 0f, -MathF.Cos(killer.Yaw));
                Vector3 victimFwd = new(MathF.Sin(firstCasualty.Yaw), 0f, -MathF.Cos(firstCasualty.Yaw));
                Assert.True(Vector3.Dot(killerFwd, killerToVictim) > 0.85f && Vector3.Dot(victimFwd, -killerToVictim) > 0.85f,
                    $"Finishing blow pair ({killer.Index} -> {firstCasualty.Index}) are not facing each other.");

                double advanceTo = Math.Max(0.5, 44.0 - cast.Time);
                scene.Advance(advanceTo);
                window.Update(2);

                bool sawFinishingAttackBeforeFall = false;
                List<string> casualtyTransitions = [];
                string prevCasualtyClip = "";

                for (int step = 0; step < 200; step++)
                {
                    window.Update(1);
                    string killerClip = renderer.ActiveClipOf(killer.Index);
                    string victimClip = renderer.ActiveClipOf(firstCasualty.Index);
                    if (cast.Time < firstCasualty.FallTime && IsAttackClip(killerClip))
                        sawFinishingAttackBeforeFall = true;
                    if (cast.Time >= firstCasualty.FallTime && victimClip.Length > 0 && victimClip != prevCasualtyClip)
                    {
                        casualtyTransitions.Add(victimClip);
                        prevCasualtyClip = victimClip;
                    }
                }

                Assert.True(sawFinishingAttackBeforeFall,
                    $"Expected paired opponent {killer.Index} to launch finishing strike before casualty {firstCasualty.Index} fell.");
                int staggerIdx = casualtyTransitions.IndexOf("Stagger");
                int fallIdx = staggerIdx >= 0 ? casualtyTransitions.IndexOf("Fall", staggerIdx + 1) : -1;
                int lieIdx = fallIdx >= 0 ? casualtyTransitions.IndexOf("Lie", fallIdx + 1) : -1;
                Assert.True(staggerIdx >= 0 && fallIdx > staggerIdx && lieIdx > fallIdx,
                    $"Expected finishing blow Stagger -> Fall -> Lie chain, observed: [{string.Join(" -> ", casualtyTransitions)}]");
                Assert.True(renderer.IsWeaponDroppedOf(firstCasualty.Index),
                    "Expected fallen melee casualty to detach and drop weapon onto the ground.");

                // Steady-state frame with no tier/visibility changes should emit zero redundant PublishChanges joint bindings.
                window.Update(2);
                Assert.Equal(0, renderer.LastPublishedJointAttachments.Length);
            }
        });
    }

    [Fact]
    public void Steady_state_step_and_publish_allocate_zero_bytes()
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
                // Warm up all AnimationInstances, HeldProps, MotionSequences, and internal snapshot buffers.
                window.Update(90);

                // Measure repeated steady-state frames covering BattleCast.Step + BattleRenderer.Publish (including
                // MotionSequence stepping, HeldProp updates/attachments, and SoldierLooks.SyncAnimation), isolated from
                // Window/UI harness allocations.
                const int framesPerTrial = 30;
                long leastAllocated = long.MaxValue;
                Vector3 feet = scene.PlayerFeet;

                for (int trial = 0; trial < 5; trial++)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int f = 0; f < framesPerTrial; f++)
                    {
                        scene.Step(1f / 60f, feet);
                        scene.Publish();
                    }
                    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                    if (allocated < leastAllocated) leastAllocated = allocated;
                }

                Assert.Equal(0L, leastAllocated);
            }
        });
    }
}
