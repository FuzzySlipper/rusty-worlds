using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.FieldOfWar;

/// <summary>
/// Crossroads trial scene for Den #13236 (Battles, trial 1: the picture of a battle).
/// Shows 100 / 200 / 400 / 800 soldiers in the field (two firing lines + a 40-man melee pocket + a 12-pounder gun and
/// 5 crewmen on a hill 400 m off) plus 400 camp reserves in rows behind each side, with black powder smoke, wind switch,
/// importance-ranked budget &amp; smoke/body occlusion, 3 rendering tiers, and pop-in telemetry.
/// </summary>
internal sealed class FieldOfWarScene : IScene
{
    private const ulong TerrainAssetId = 1, TerrainColliderId = 1;
    private static readonly Vector3 TowardSun = Vector3.Normalize(new Vector3(0.62f, 0.56f, 0.48f));
    private static readonly Color Air = Color.FromSrgb(0.62f, 0.76f, 0.90f), Haze = Color.FromSrgb(0.98f, 0.93f, 0.82f);

    private readonly IEngineContext engine;
    private readonly PlayTime play;
    private readonly BoxWorld world;
    private readonly WalkGrid grid;
    private readonly Light sun;
    private readonly ulong sunId;
    private readonly MeshResource terrainMesh;
    private readonly Appearance terrainLook;
    private readonly Material[] terrainMaterials;
    private readonly FarFigures farFigures;
    private SoldierLooks? soldierLooks;
    private readonly PowderField powder;
    private readonly BattleCast cast;
    private BattleRenderer? renderer;
    // Pending render settings kept on the scene so headless words runs work without opening GLBs and apply cleanly on first Publish().
    private ShadowsMode shadowsMode = ShadowsMode.Near50m;
    private ReserveMode reserveMode = ReserveMode.Static;
    private RigMode rigMode = RigMode.Pruned22;
    private bool smokeBodyCulling = true;
    private int priorityBudget;

    private Action<Vector3, float>? setDown;
    private Vector3 playerFeet;
    private Vector3 lookForward = -Vector3.UnitZ;
    private Vector3? seenFrom;
    private Vector3? looksAt;
    private string currentVantage = "front";
    private bool isSeen;
    private double lastStepMs, lastPublishMs;
    private double maxStepMs, maxPublishMs;
    private int frameSamples;
    private double sumStepMs, sumPublishMs;

    internal FieldOfWarScene(Making making)
    {
        (engine, play) = (making.Engine, making.Play);
        // Dark BoxWorld (no default lamp/sun) so we control the sun's shadow switch cleanly for benchmarking.
        world = making.World([], dark: true);
        sunId = BoxWorld.NextLight();
        sun = engine.Graphics.CreateLight(MakeSun(shadows: true));
        (terrainMesh, terrainLook, terrainMaterials) = FieldLand.CreateTerrain(engine);
        engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(
            world.Session,
            new[] { new StaticMeshAsset(TerrainAssetId, new MeshResourceReference(terrainMesh), 0, 0, 0, 0) },
            ReadOnlyMemory<Vector3>.Empty,
            ReadOnlyMemory<Triangle>.Empty,
            new[] { new StaticMeshInstance(TerrainColliderId, TerrainAssetId, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));

        Ground = new WalkGround(new Barriers(engine.Spatial, world.Session));
        grid = world.WaysOf(1, 2f);
        grid.Derive(new Vector3(-130, -2, -110), new Vector3(130, 12, 110));

        farFigures = new FarFigures(engine);
        powder = new PowderField(engine);
        cast = new BattleCast(fieldCount: 200);

        // Start behind the blue front line looking north across the valley toward the red line & 400 m gun hill.
        FieldLand.Vantage first = FieldLand.Vantages[0];
        playerFeet = first.Feet;
        looksAt = first.LookAt;
        lookForward = Vector3.Normalize(first.LookAt - (first.Feet + Vector3.UnitY * 1.65f));
        PlayerYawDegrees = MathF.Atan2(lookForward.X, -lookForward.Z) * 180f / MathF.PI;
    }

    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid;
    public Vector3 PlayerFeet => playerFeet;
    public float PlayerYawDegrees { get; }
    public float DrawnTo => 950f;
    public Vector3? LooksAt => looksAt;
    public string Place => Keys.FieldOfWar;

    internal BattleCast Cast => cast;
    internal BattleRenderer? Renderer => renderer;
    internal SoldierLooks? Looks => soldierLooks;

    public void MovesPlayer(Action<Vector3> withOrigin, Action<Vector3, float> to) => setDown = to;
    public void Look(Vector3 forward) => lookForward = forward;
    public void SeenFrom(Vector3? eyes) => seenFrom = eyes;

    public void IsSeen(bool seen)
    {
        isSeen = seen;
        ICameraViewService view = engine.CameraView;
        if (!seen)
        {
            engine.PowderSmoke.Clear();
            engine.PowderSmoke.SetLook(default);
            engine.CameraView.SetWind(new WindRequest(Vector2.Zero, 0f, 0f));
            view.ClearSkyBackground(default);
            view.SetSkyLight(default);
            view.SetClouds(new(Coverage: 0, Vector2.Zero, Altitude: 1, Scale: 1, Vector3.One));
            view.SetFog(new(FogMode.Off, default, 0, 0, 0));
            view.SetAtmosphere(default);
            view.SetToneMapping(new(ToneMappingOperator.None, 1));
            return;
        }
        view.SetBackgroundColor(new(Air));
        view.SetSkyLight(new(Intensity: 0.78f));
        view.SetClouds(new(Coverage: 0.36f, Drift: new Vector2(5, 2), Altitude: 1100, Scale: 620, Color: Vector3.One));
        view.SetFog(new(FogMode.ExponentialSquared, Air, 0, 0, 2f / 3200f));
        view.SetAtmosphere(new(FogBaseHeight: 0, FogFalloffHeight: 0, HazeColor: Haze, HazeExponent: 10, SunRadiusDegrees: 1.3f, SunHalo: 0.25f));
        view.SetToneMapping(new(ToneMappingOperator.AcesFilmic, 1.05f));
        powder.SetWind(powder.Wind);
    }

    public void Step(float seconds, Vector3 feet)
    {
        playerFeet = feet;
        long t0 = Stopwatch.GetTimestamp();
        cast.Step(seconds, powder, emitParticles: true);
        powder.Step(seconds);
        lastStepMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        sumStepMs += lastStepMs;
        if (lastStepMs > maxStepMs) maxStepMs = lastStepMs;
    }

    private BattleRenderer EnsureRenderer()
    {
        if (renderer is not null) return renderer;
        soldierLooks ??= new SoldierLooks(engine);
        renderer = new BattleRenderer(engine, soldierLooks, farFigures)
        {
            Shadows = shadowsMode,
            Reserves = reserveMode,
            Rig = rigMode,
            SmokeBodyCulling = smokeBodyCulling,
            Budget = priorityBudget,
        };
        return renderer;
    }

    public void Publish()
    {
        long t0 = Stopwatch.GetTimestamp();
        Vector3 eye = seenFrom ?? (playerFeet + Vector3.UnitY * 1.65f);
        EnsureRenderer().Publish(cast, powder, terrainLook, eye, lookForward, allowSmokeQuery: true);
        lastPublishMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        sumPublishMs += lastPublishMs;
        if (lastPublishMs > maxPublishMs) maxPublishMs = lastPublishMs;
        frameSamples++;
    }

    public string Notice(Func<InputAction, string, string> key) =>
        string.Create(CultureInfo.InvariantCulture,
            $"Field of war ({currentVantage}, t={cast.Time:0}s) — field {renderer?.DrawnField ?? 0}/{cast.FieldCount}, reserves {renderer?.DrawnReserves ?? 0}/{cast.ReserveCount} ({reserveMode}) | near {renderer?.DrawnNear ?? 0} mid {renderer?.DrawnMid ?? 0} far {renderer?.DrawnFar ?? 0} | smoke-culled {renderer?.CulledBySmoke ?? 0}, clouds {powder.CloudCount}");

    public string Help(Func<InputAction, string, string> key) =>
        "Trial 1 (#13236): two lines of soldiers, a 40-man melee on the west flank, a 12-pounder gun on the 400 m hill, and camps with rows of reserves. Open the developer menu (`) or type /battle.view melee, /battle.count 200, /battle.budget 60, /battle.advance 180.";

    public IReadOnlyList<DeveloperPage> Pages =>
    [
        new("field-of-war", "Field of war", page =>
        {
            page.Choice("Field soldiers", $"{cast.FieldCount}", [("100", "battle.count 100"), ("200", "battle.count 200"), ("400", "battle.count 400"), ("800", "battle.count 800")]);
            page.Choice("Reserve rows (400)", $"{reserveMode}".ToLowerInvariant(), [("static", "battle.reserves static"), ("merged", "battle.reserves merged"), ("off", "battle.reserves off")]);
            page.Choice("Shadows", ShadowsName(), [("near-50m", "battle.shadows near-50m"), ("all", "battle.shadows all"), ("off", "battle.shadows off")]);
            page.Choice("Mid rig", rigMode == RigMode.Pruned22 ? "pruned" : "full125", [("pruned (22j)", "battle.rig pruned"), ("full (125j)", "battle.rig full125")]);
            page.Choice("Priority budget", priorityBudget == 0 ? "all" : $"{priorityBudget}", [("all", "battle.budget 0"), ("60", "battle.budget 60"), ("100", "battle.budget 100"), ("200", "battle.budget 200"), ("400", "battle.budget 400")]);
            page.Switch("Powder smoke", powder.Enabled, "battle.smoke on", "battle.smoke off", "Musket volleys and 12-pounder smoke clouds.");
            page.Choice("Wind", powder.Wind == WindMode.Light ? "light" : "none", [("light", "battle.wind light"), ("none", "battle.wind none")]);
            page.Switch("Smoke & body culling", smokeBodyCulling, "battle.cull on", "battle.cull off", "Hide companies behind thick smoke (<0.02) and fighters behind 3+ bodies.");
            page.Under("Places");
            foreach (FieldLand.Vantage v in FieldLand.Vantages)
                page.Button(v.Name, $"battle.view {v.Name}", v.Description);
            page.Under("Actions");
            page.Button("Fire volley now", "battle.volley", "Every front company fires at once.");
            page.Button("Send reserve relief", "battle.relief", "Next reserve company marches out of camp toward the front.");
            page.Button("Advance timeline 60 s", "battle.advance 60", "Jump the cast (reliefs & falls) ahead 1 minute without bursting smoke; use time.speed for real smoke build-up.");
            page.Button("Advance timeline 300 s", "battle.advance 300", "Jump the cast ahead 5 minutes; use time.speed for real smoke build-up.");
            page.Button("Reset pop counters", "battle.reset-stats", "Zero pop-in and timing accumulators.");
        }),
    ];

    /// <summary>Deterministic simulation observation (identical in headless words and windowed runs).</summary>
    public JsonObject Observe() => new()
    {
        ["scene"] = "field-of-war",
        ["vantage"] = currentVantage,
        ["time"] = Math.Round(cast.Time, 2),
        ["fieldCount"] = cast.FieldCount,
        ["reserveCount"] = cast.ReserveCount,
        ["reserveMode"] = reserveMode.ToString().ToLowerInvariant(),
        ["shadows"] = ShadowsName(),
        ["rig"] = rigMode == RigMode.Pruned22 ? "pruned22" : "full125",
        ["budget"] = priorityBudget,
        ["smokeEnabled"] = powder.Enabled,
        ["wind"] = powder.Wind.ToString().ToLowerInvariant(),
        ["culling"] = smokeBodyCulling,
        ["farSoldierTriangles"] = farFigures.FarSoldierTriangles,
        ["volleys"] = cast.TotalVolleysFired,
        ["gunShots"] = cast.GunShotsFired,
        ["reliefs"] = cast.ReliefsDispatched,
        ["burntKg"] = Math.Round(powder.BurntGrams / 1000.0, 2),
    };

    /// <summary>Deterministic simulation state without wall-clock timings or per-frame render counters.</summary>
    public string Everything() => Observe().ToJsonString();

    // --- Live-debug & developer commands ---

    internal string SetFieldCount(int count)
    {
        if (count is not (100 or 200 or 400 or 800)) return "Count must be 100, 200, 400, or 800.";
        renderer?.ClearSlots();
        powder.Clear();
        cast.Rebuild(count);
        ResetTimings();
        renderer?.ResetPopTracking(cast.Time, graceSeconds: 0.6, forceResetDeadline: true);
        return $"Field soldiers set to {cast.FieldCount} (+ {cast.ReserveCount} camp reserves).";
    }

    internal string SetReserves(string mode)
    {
        reserveMode = mode.ToLowerInvariant() switch
        {
            "static" => ReserveMode.Static,
            "merged" => ReserveMode.Merged,
            "off" => ReserveMode.Off,
            _ => throw new ArgumentException("Use static, merged, or off."),
        };
        if (renderer is not null)
        {
            renderer.Reserves = reserveMode;
            renderer.SuppressPopsBriefly(cast.Time);
        }
        ResetTimings();
        return $"Camp reserve rows ({cast.ReserveCount}): {reserveMode}.";
    }

    internal string SetShadows(string mode)
    {
        shadowsMode = mode.ToLowerInvariant() switch
        {
            "near-50m" or "near" => ShadowsMode.Near50m,
            "all" or "on" => ShadowsMode.All,
            "off" or "none" => ShadowsMode.Off,
            _ => throw new ArgumentException("Use near-50m, all, or off."),
        };
        if (renderer is not null) renderer.Shadows = shadowsMode;
        engine.Graphics.UpdateLight(new LightUpdateRequest(sun, MakeSun(shadows: shadowsMode != ShadowsMode.Off)));
        ResetTimings();
        return $"Shadows: {ShadowsName()}.";
    }

    internal string SetRig(string mode)
    {
        rigMode = mode.ToLowerInvariant() switch
        {
            "pruned" or "22" => RigMode.Pruned22,
            "full125" or "full" or "125" => RigMode.Full125,
            _ => throw new ArgumentException("Use pruned or full125."),
        };
        if (renderer is not null)
        {
            renderer.Rig = rigMode;
            renderer.SuppressPopsBriefly(cast.Time);
        }
        ResetTimings();
        return $"Mid soldier rig: {rigMode}.";
    }

    internal string SetBudget(int budget)
    {
        priorityBudget = Math.Max(0, budget);
        if (renderer is not null)
        {
            renderer.Budget = priorityBudget;
            renderer.SuppressPopsBriefly(cast.Time);
        }
        ResetTimings();
        return priorityBudget == 0 ? "Priority budget: unlimited." : $"Priority budget: {priorityBudget} drawn soldiers.";
    }

    internal string SetSmoke(bool on)
    {
        powder.SetEnabled(on);
        renderer?.SuppressPopsBriefly(cast.Time);
        ResetTimings();
        return on ? "Powder smoke: on." : "Powder smoke: off.";
    }

    internal string SetWind(string mode)
    {
        WindMode next = mode.ToLowerInvariant() switch
        {
            "light" or "on" => WindMode.Light,
            "none" or "off" => WindMode.None,
            _ => throw new ArgumentException("Use light or none."),
        };
        powder.SetWind(next);
        return $"Wind: {next}.";
    }

    internal string SetCull(bool on)
    {
        smokeBodyCulling = on;
        if (renderer is not null)
        {
            renderer.SmokeBodyCulling = on;
            renderer.SuppressPopsBriefly(cast.Time);
        }
        ResetTimings();
        return on ? "Smoke & body culling: on." : "Smoke & body culling: off.";
    }

    internal string SetView(string name)
    {
        int idx = Array.FindIndex(FieldLand.Vantages, v => v.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return $"Unknown vantage '{name}'. Choose: {string.Join(", ", FieldLand.Vantages.Select(v => v.Name))}.";
        FieldLand.Vantage v = FieldLand.Vantages[idx];
        currentVantage = v.Name;
        playerFeet = v.Feet;
        looksAt = v.LookAt;
        lookForward = Vector3.Normalize(v.LookAt - (v.Feet + Vector3.UnitY * 1.65f));
        float yaw = MathF.Atan2(lookForward.X, -lookForward.Z);
        setDown?.Invoke(v.Feet, yaw);
        renderer?.ResetPopTracking(cast.Time, graceSeconds: 0.5);
        ResetTimings();
        return $"Moved to {v.Name}: {v.Description}";
    }

    internal string SetLook(float x, float z, float targetX, float targetZ, float targetAbove = 1.2f)
    {
        Vector3 feet = FieldLand.Point(x, z);
        Vector3 target = FieldLand.Point(targetX, targetZ, targetAbove);
        currentVantage = "custom";
        playerFeet = feet;
        looksAt = target;
        lookForward = Vector3.Normalize(target - (feet + Vector3.UnitY * 1.65f));
        float yaw = MathF.Atan2(lookForward.X, -lookForward.Z);
        setDown?.Invoke(feet, yaw);
        renderer?.ResetPopTracking(cast.Time, graceSeconds: 0.5);
        ResetTimings();
        return string.Create(CultureInfo.InvariantCulture, $"Moved camera to ({x:0.#}, {z:0.#}) looking at ({targetX:0.#}, {targetZ:0.#}, +{targetAbove:0.#}).");
    }

    internal string FireVolley()
    {
        cast.TriggerImmediateVolley(powder, emitParticles: true);
        powder.Step(0f);
        powder.RefreshCloudCount();
        return $"Volley fired (total volleys {cast.TotalVolleysFired}, clouds {powder.CloudCount}, burnt {powder.BurntGrams / 1000.0:F2} kg).";
    }

    internal string SendRelief() =>
        cast.DispatchNextRelief()
            ? $"Reserve company dispatched (total reliefs {cast.ReliefsDispatched})."
            : "All reserve companies have already marched out.";

    /// <summary>
    /// Advances the deterministic battle cast (relief marches, falls, volley schedule) by <paramref name="seconds"/>
    /// WITHOUT dumping minutes of un-drifted smoke clouds into a single Engine frame. Only the final volley window
    /// emits fresh smoke; real multi-minute smoke build-up and wind tests must run in admitted Engine time (e.g. <c>time.speed</c>).
    /// </summary>
    internal string Advance(double seconds)
    {
        seconds = Math.Clamp(seconds, 0.5, 900.0);
        const float dt = 0.25f;
        double left = seconds;
        while (left > 0.001)
        {
            float step = (float)Math.Min(dt, left);
            bool finalWindow = left <= 2.0;
            cast.Step(step, powder, emitParticles: finalWindow, emitSmoke: finalWindow);
            powder.Step(step);
            left -= step;
        }
        powder.RefreshCloudCount();
        renderer?.SuppressPopsBriefly(cast.Time, graceSeconds: 0.4);
        ResetTimings();
        return string.Create(CultureInfo.InvariantCulture,
            $"Advanced cast {seconds:0.#} s to t={cast.Time:0.#} s (volleys={cast.TotalVolleysFired}, gunShots={cast.GunShotsFired}, reliefs={cast.ReliefsDispatched}, clouds={powder.CloudCount}; use time.speed for multi-minute smoke drift).");
    }

    internal string ResetStats()
    {
        ResetTimings();
        renderer?.ResetPopTracking(cast.Time, graceSeconds: 0.0, forceResetDeadline: true);
        return "Timing and pop-in counters reset.";
    }

    internal JsonObject StatsJson()
    {
        double avgStep = frameSamples > 0 ? sumStepMs / frameSamples : lastStepMs;
        double avgPub = frameSamples > 0 ? sumPublishMs / frameSamples : lastPublishMs;
        JsonArray pops = [];
        if (renderer is not null)
        {
            foreach (PopEvent p in renderer.WorstPops)
            {
                pops.Add(new JsonObject
                {
                    ["time"] = Math.Round(p.Time, 2),
                    ["soldier"] = p.SoldierIndex,
                    ["side"] = p.Side.ToString(),
                    ["role"] = p.Role.ToString(),
                    ["kind"] = p.Kind,
                    ["detail"] = p.Detail,
                    ["distance"] = Math.Round(p.Distance, 1),
                    ["transmittance"] = Math.Round(p.Transmittance, 4),
                    ["bodyBlockers"] = p.BodyBlockers,
                    ["inFrustum"] = p.InFrustum,
                    ["heightPx"] = Math.Round(p.ApproxHeightPx, 1),
                    ["visiblePop"] = p.VisiblePop,
                    ["x"] = Math.Round(p.Position.X, 1),
                    ["y"] = Math.Round(p.Position.Y, 1),
                    ["z"] = Math.Round(p.Position.Z, 1),
                });
            }
        }
        return new JsonObject
        {
            ["scene"] = "field-of-war",
            ["vantage"] = currentVantage,
            ["time"] = Math.Round(cast.Time, 2),
            ["fieldCount"] = cast.FieldCount,
            ["reserveCount"] = cast.ReserveCount,
            ["reserveMode"] = reserveMode.ToString().ToLowerInvariant(),
            ["shadows"] = ShadowsName(),
            ["rig"] = rigMode == RigMode.Pruned22 ? "pruned22" : "full125",
            ["budget"] = priorityBudget,
            ["smokeEnabled"] = powder.Enabled,
            ["wind"] = powder.Wind.ToString().ToLowerInvariant(),
            ["culling"] = smokeBodyCulling,
            ["hasLoadClip"] = soldierLooks?.HasLoadClip ?? false,
            ["farSoldierTriangles"] = farFigures.FarSoldierTriangles,
            ["midMusketTriangles"] = farFigures.MidMusketTriangles,
            ["drawnField"] = renderer?.DrawnField ?? 0,
            ["drawnReserves"] = renderer?.DrawnReserves ?? 0,
            ["marchingReliefsDrawn"] = renderer?.MarchingReliefsDrawn ?? 0,
            ["drawnTotal"] = (renderer?.DrawnField ?? 0) + (renderer?.DrawnReserves ?? 0),
            ["drawnNear"] = renderer?.DrawnNear ?? 0,
            ["drawnMid"] = renderer?.DrawnMid ?? 0,
            ["drawnFar"] = renderer?.DrawnFar ?? 0,
            ["drawnWeapons"] = renderer?.DrawnWeapons ?? 0,
            ["heldWeaponsAttached"] = renderer?.HeldWeaponsAttached ?? 0,
            ["droppedWeaponsDrawn"] = renderer?.DroppedWeaponsDrawn ?? 0,
            ["drawnShadows"] = renderer?.DrawnShadows ?? 0,
            ["culledBySmoke"] = renderer?.CulledBySmoke ?? 0,
            ["culledByBodies"] = renderer?.CulledByBodies ?? 0,
            ["culledByBehind"] = renderer?.CulledByBehind ?? 0,
            ["culledByBudget"] = renderer?.CulledByBudget ?? 0,
            ["gunCrewDrawn"] = renderer?.GunCrewDrawn ?? 0,
            ["officersAndFlagsDrawn"] = renderer?.OfficersAndFlagsDrawn ?? 0,
            ["meleeDrawn"] = renderer?.MeleeDrawn ?? 0,
            ["skinnedPlaying"] = renderer?.ActiveSkinnedPlaying ?? 0,
            ["skinnedPaused"] = renderer?.ActiveSkinnedPaused ?? 0,
            ["liveAnimInstances"] = renderer?.LiveAnimInstances ?? 0,
            ["animCreatedTotal"] = renderer?.AnimCreatedTotal ?? 0,
            ["animDisposedTotal"] = renderer?.AnimDisposedTotal ?? 0,
            ["liveFactCount"] = renderer?.LiveFactCount ?? 0,
            ["volleys"] = cast.TotalVolleysFired,
            ["gunShots"] = cast.GunShotsFired,
            ["reliefs"] = cast.ReliefsDispatched,
            ["clouds"] = powder.CloudCount,
            ["peakClouds"] = powder.PeakCloudCount,
            ["hitCloudCap"] = powder.HitCloudCap,
            ["burntKg"] = Math.Round(powder.BurntGrams / 1000.0, 2),
            ["cpuStepMsAvg"] = Math.Round(avgStep, 3),
            ["cpuPublishMsAvg"] = Math.Round(avgPub, 3),
            ["cpuStepMsMax"] = Math.Round(maxStepMs, 3),
            ["cpuPublishMsMax"] = Math.Round(maxPublishMs, 3),
            ["frames"] = frameSamples,
            ["showHideTransitions"] = renderer?.TotalShowHideTransitions ?? 0,
            ["visibleShowHidePops"] = renderer?.VisibleShowHidePops ?? 0,
            ["smokeEdgeShowHide"] = renderer?.SmokeEdgeShowHide ?? 0,
            ["tierTransitions"] = renderer?.TotalTierTransitions ?? 0,
            ["visibleTierPops"] = renderer?.VisibleTierPops ?? 0,
            ["worstPops"] = pops,
        };
    }

    private void ResetTimings()
    {
        frameSamples = 0;
        sumStepMs = 0;
        sumPublishMs = 0;
        maxStepMs = 0;
        maxPublishMs = 0;
    }

    private string ShadowsName() => shadowsMode switch
    {
        ShadowsMode.Near50m => "near-50m",
        ShadowsMode.All => "all",
        _ => "off",
    };

    private LightRequest MakeSun(bool shadows) => new(sunId, false, 0, new LightDescriptor(
        LightKind.Directional, new Vector3(1, 0.95f, 0.86f), 2.5f, true,
        Vector3.Zero, -TowardSun, shadows, shadows ? 140f : 0f, 0, 0, 0,
        shadows ? LightShadowIntent.Requested : LightShadowIntent.Disabled, 2048, 0, shadows));

    public void About(List<Thing> things)
    {
        things.Add(new Thing("gun", ThingKind.Something, cast.GunPosition, new(1.2f, 1.5f)));
        things.Add(new Thing("melee", ThingKind.Place, FieldLand.Point(FieldLand.MeleeCentre.X, FieldLand.MeleeCentre.Y), new(4f, 2f)));
        things.Add(new Thing("blue-line", ThingKind.Place, FieldLand.Point(FieldLand.BlueLine.X, FieldLand.BlueLine.Y), new(4f, 2f)));
        things.Add(new Thing("red-line", ThingKind.Place, FieldLand.Point(FieldLand.RedLine.X, FieldLand.RedLine.Y), new(4f, 2f)));
        things.Add(new Thing("blue-camp", ThingKind.Place, FieldLand.Point(FieldLand.BlueCamp.X, FieldLand.BlueCamp.Y), new(4f, 2f)));
        things.Add(new Thing("red-camp", ThingKind.Place, FieldLand.Point(FieldLand.RedCamp.X, FieldLand.RedCamp.Y), new(4f, 2f)));
    }

    public void Dispose()
    {
        if (isSeen) IsSeen(false);
        renderer?.Dispose();
        powder.Dispose();
        soldierLooks?.Dispose();
        farFigures.Dispose();
        terrainLook.Dispose();
        terrainMesh.Dispose();
        foreach (Material m in terrainMaterials) m.Dispose();
        sun.Dispose();
        world.Dispose();
    }
}

/// <summary>Live-debug commands (<c>battle.*</c>) for <see cref="FieldOfWarScene"/> so benchmarks and Patch can switch every factor cleanly.</summary>
internal sealed class FieldOfWarDebugModule(Func<Stage> stage) : IDebugCommandModule
{
    private FieldOfWarScene? Active => stage().Scene as FieldOfWarScene;

    private DebugCommandResult Run(Func<FieldOfWarScene, string> act)
    {
        if (Active is not { } scene) return DebugCommandResult.Failure(DebugCommandStatus.ModuleUnavailable, "Switch to the field-of-war scene first (scene.start field-of-war).");
        try { return DebugCommandResult.Success(act(scene)); }
        catch (ArgumentException ex) { return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, ex.Message); }
    }

    [DebugCommand("battle.count", Description = "Set field soldier count (100, 200, 400, or 800), separate from the 400 camp reserves.")]
    public DebugCommandResult Count(int count) => Run(s => s.SetFieldCount(count));

    [DebugCommand("battle.reserves", Description = "Set camp reserve rows: static, merged, or off.")]
    public DebugCommandResult Reserves(string mode) => Run(s => s.SetReserves(mode));

    [DebugCommand("battle.shadows", Description = "Set shadow casting: near-50m, all, or off.")]
    public DebugCommandResult Shadows(string mode) => Run(s => s.SetShadows(mode));

    [DebugCommand("battle.rig", Description = "Set mid-tier soldier skeleton: pruned (22 joints) or full125 (125 joints).")]
    public DebugCommandResult Rig(string mode) => Run(s => s.SetRig(mode));

    [DebugCommand("battle.budget", Description = "Cap total drawn soldiers by docs/battles.md importance order (0 = unlimited, e.g. 60 or 100 in melee).")]
    public DebugCommandResult Budget(int max) => Run(s => s.SetBudget(max));

    [DebugCommand("battle.smoke", Description = "Switch powder smoke on or off.")]
    public DebugCommandResult Smoke(string onOff) => Run(s => s.SetSmoke(ParseBool(onOff)));

    [DebugCommand("battle.wind", Description = "Switch battlefield wind: light or none.")]
    public DebugCommandResult Wind(string mode) => Run(s => s.SetWind(mode));

    [DebugCommand("battle.cull", Description = "Switch PowderSmoke.ReadAlong + 3-body occlusion culling on or off.")]
    public DebugCommandResult Cull(string onOff) => Run(s => s.SetCull(ParseBool(onOff)));

    [DebugCommand("battle.view", Description = "Move to a named vantage: front, line, melee, smoke, hill, camp, or overview.")]
    public DebugCommandResult View(string name) => Run(s => s.SetView(name));

    [DebugCommand("battle.look", Description = "Place the camera at ground (x, z) looking at (tx, tz, above).")]
    public DebugCommandResult LookAt(float x, float z, float tx, float tz, float above = 1.2f) => Run(s => s.SetLook(x, z, tx, tz, above));

    [DebugCommand("battle.volley", Description = "Fire an immediate volley from all front-line companies.")]
    public DebugCommandResult Volley() => Run(s => s.FireVolley());

    [DebugCommand("battle.relief", Description = "Dispatch the next camp reserve company to march toward the front.")]
    public DebugCommandResult Relief() => Run(s => s.SendRelief());

    [DebugCommand("battle.advance", Description = "Advance the deterministic cast (reliefs, falls, volley phase) by N seconds (up to 900) without bursting un-drifted smoke; use time.speed for real smoke buildup.")]
    public DebugCommandResult Advance(double seconds) => Run(s => s.Advance(seconds));

    [DebugCommand("battle.reset-stats", Description = "Reset timing and pop-in counters.")]
    public DebugCommandResult ResetStats() => Run(s => s.ResetStats());

    [DebugCommand("battle.stats", Description = "Read JSON metrics: field/reserve drawn counts, tiers, culling breakdown, smoke clouds, CPU ms, and pop-in counts.")]
    public DebugCommandResult Stats() => Run(s => s.StatsJson().ToJsonString());

    private static bool ParseBool(string text) => text.ToLowerInvariant() switch
    {
        "on" or "true" or "1" or "yes" => true,
        "off" or "false" or "0" or "no" => false,
        _ => throw new ArgumentException("Use on or off."),
    };
}
