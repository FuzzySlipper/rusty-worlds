using System.Numerics;
using Crossroads.Towns;
using RustyWorlds.Land;
using RustyWorlds.Roads;

namespace Crossroads.Island;

/// <summary>One named settlement or landmark reachable on the procedural island's overland travel network.</summary>
internal sealed record IslandLandmark(
    string Id,
    string Name,
    string Kind,
    Vector3 Position,
    string Icon,
    string Subtitle,
    bool IsSettlement = false);

/// <summary>
/// Builds a real <see cref="RoadNetwork"/> and <see cref="IOpenGround"/> over the 7 km procedural <see cref="IslandLand"/>
/// linking the trailhead outlook, bridge, wayside shelter, open village, walled village, highland lake, coastal pier,
/// and outer watch trail — plus shuttle routes for the three living travelling parties.
/// </summary>
internal sealed class IslandTravelGraph
{
    internal const string OutlookId = "outlook";
    internal const string BridgeId = "bridge";
    internal const string ShelterId = "shelter";
    internal const string VillageId = "village";
    internal const string WalledId = "walled-village";
    internal const string LakeId = "lake";
    internal const string CoastId = "coast";
    internal const string OuterRidgeId = "outer-ridge";

    internal const string IconOutlook = "product-content/ui-art/travel/landmark-outlook.png";
    internal const string IconBridge = "product-content/ui-art/travel/landmark-bridge.png";
    internal const string IconShelter = "product-content/ui-art/travel/landmark-shelter.png";
    internal const string IconVillage = "product-content/ui-art/travel/landmark-village.png";
    internal const string IconWalled = "product-content/ui-art/travel/landmark-walled.png";
    internal const string IconLake = "product-content/ui-art/travel/landmark-lake.png";
    internal const string IconCoast = "product-content/ui-art/travel/landmark-coast.png";

    private readonly IslandLand land;
    private readonly string place;

    internal IslandTravelGraph(IslandLand land, string place, IEnumerable<LaidTown> standing)
    {
        this.land = land;
        this.place = place;
        OpenGround = new IslandOpenGround(land, place);

        List<IslandLandmark> landmarks = [];
        List<Road> roads = [];
        List<RoadJunction> junctions = [];
        List<RoadPlace> places = [];

        LaidTown? openVillage = standing.FirstOrDefault(t => !t.IsStone);
        LaidTown? walledVillage = standing.FirstOrDefault(t => t.IsStone);

        Vector3 outlookPos = land.Start;
        landmarks.Add(new IslandLandmark(OutlookId, "Trailhead Outlook", "outlook", outlookPos, IconOutlook, "Starting ridge"));

        Road? mainTrail = null;
        Road? villageRoad = null;
        Road? walledRoad = null;
        double walledForkMetres = 0;

        if (land.Trail is IslandTrail trail)
        {
            Vector3[] trailLine = [.. trail.Road.Line.Select(p => new Vector3((float)p.X, (float)p.Height, (float)p.Z))];
            mainTrail = new Road("main-trail", place, trailLine);
            roads.Add(mainTrail);
            places.Add(new RoadPlace(OutlookId, new OnRoad(mainTrail, 0)));
            places.Add(new RoadPlace(ShelterId, new OnRoad(mainTrail, mainTrail.Length)));

            RoadCrossing bridge = trail.Road.Crossings[0];
            Vector3 bridgeMid = new((float)((bridge.From.X + bridge.To.X) * 0.5), 0, (float)((bridge.From.Z + bridge.To.Z) * 0.5));
            bridgeMid.Y = (float)land.Walks(bridgeMid.X, bridgeMid.Z).Height;
            double bridgeMetres = NearestMetres(mainTrail, bridgeMid);
            landmarks.Add(new IslandLandmark(BridgeId, "River Bridge", "bridge", bridgeMid, IconBridge, "Stone-and-timber crossing"));
            places.Add(new RoadPlace(BridgeId, new OnRoad(mainTrail, bridgeMetres)));

            landmarks.Add(new IslandLandmark(ShelterId, "Wayside Shelter", "shelter", trail.Door, IconShelter, "Trailhead camp"));

            if (land.Village is IslandVillage iv && openVillage is not null)
            {
                Vector3[] vLine = [.. iv.Road.Line.Select(p => new Vector3((float)p.X, (float)p.Height, (float)p.Z))];
                // Snap start to main-trail end for an exact junction.
                vLine[0] = mainTrail.At(mainTrail.Length).Feet;
                villageRoad = new Road("village-road", place, vLine);
                roads.Add(villageRoad);
                junctions.Add(new RoadJunction("shelter-fork", [new OnRoad(mainTrail, mainTrail.Length), new OnRoad(villageRoad, 0)]));
                Vector3 vPos = vLine[^1];
                landmarks.Add(new IslandLandmark(VillageId, openVillage.Name, "village", vPos, IconVillage, "Open settlement", IsSettlement: true));
                places.Add(new RoadPlace(VillageId, new OnRoad(villageRoad, villageRoad.Length)));
            }

            if (land.Walls is IslandWalls iw && walledVillage is not null)
            {
                Vector3[] wLine = [.. iw.Road.Line.Select(p => new Vector3((float)p.X, (float)p.Height, (float)p.Z))];
                walledForkMetres = NearestMetres(mainTrail, wLine[0]);
                // Avoid colliding right on top of 0 or mainTrail.Length so junctions stay clean.
                walledForkMetres = Math.Clamp(walledForkMetres, Math.Min(1, mainTrail.Length * 0.1), Math.Max(0, mainTrail.Length - 1));
                wLine[0] = mainTrail.At(walledForkMetres).Feet;
                walledRoad = new Road("walled-road", place, wLine);
                roads.Add(walledRoad);
                junctions.Add(new RoadJunction("walls-fork", [new OnRoad(mainTrail, walledForkMetres), new OnRoad(walledRoad, 0)]));
                Vector3 wPos = wLine[^1];
                landmarks.Add(new IslandLandmark(WalledId, walledVillage.Name, "walled-village", wPos, IconWalled, "Fortified town", IsSettlement: true));
                places.Add(new RoadPlace(WalledId, new OnRoad(walledRoad, walledRoad.Length)));
            }
        }

        // Outer island landmarks (lake, coast, outer watch ridge) picked on dry walkable ground away from villages.
        Vector3 lakePos = PickDryLandmark(land.Places.Lakes, outlookPos, minDist: 280, maxDist: 1600)
            ?? OffsetDry(outlookPos, new Vector3(460, 0, -280));
        Vector3 coastPos = PickDryLandmark(land.Places.Coast, outlookPos, minDist: 380, maxDist: 1900)
            ?? OffsetDry(outlookPos, new Vector3(-520, 0, 320));
        Vector3 ridgeAnchor = land.Trail is IslandTrail t ? t.Door : outlookPos;
        Vector3 outerRidgePos = OffsetDry(ridgeAnchor, new Vector3(360, 0, 340), avoid: [outlookPos, lakePos, coastPos]);

        landmarks.Add(new IslandLandmark(LakeId, "Highland Lake", "lake", lakePos, IconLake, "Alpine shore"));
        landmarks.Add(new IslandLandmark(CoastId, "Coastal Pier", "coast", coastPos, IconCoast, "Bay landing"));
        landmarks.Add(new IslandLandmark(OuterRidgeId, "Outer Watch Trail", "outlook", outerRidgePos, IconOutlook, "Raider frontier"));

        // Build scenic dry-land outer roads linking main trail landmarks to the wild landmarks so both
        // road-only routing AND patrolling bands traverse real terrain heights.
        if (mainTrail is null)
        {
            Vector3[] fallbackLine = SampleDryPolyline(outlookPos, lakePos);
            Road fallback = new("main-trail", place, fallbackLine);
            roads.Add(fallback);
            mainTrail = fallback;
            places.Add(new RoadPlace(OutlookId, new OnRoad(fallback, 0)));
            places.Add(new RoadPlace(LakeId, new OnRoad(fallback, fallback.Length)));
            landmarks.RemoveAll(l => l.Id == LakeId);
            landmarks.Add(new IslandLandmark(LakeId, "Highland Lake", "lake", fallbackLine[^1], IconLake, "Alpine shore"));
        }

        // Build outer road from shelter (or outlook) -> outer ridge -> lake -> coast.
        Road? outerA = TryAddScenicRoad("outer-ridge-road", villageRoad is not null ? villageRoad.At(villageRoad.Length).Feet : mainTrail.At(mainTrail.Length).Feet, outerRidgePos, roads, out Vector3 ridgeActual);
        if (outerA is not null)
        {
            OnRoad anchor = villageRoad is not null ? new OnRoad(villageRoad, villageRoad.Length) : new OnRoad(mainTrail, mainTrail.Length);
            junctions.Add(new RoadJunction("outer-east-fork", [anchor, new OnRoad(outerA, 0)]));
            places.Add(new RoadPlace(OuterRidgeId, new OnRoad(outerA, outerA.Length)));
            ReplaceLandmarkPos(landmarks, OuterRidgeId, ridgeActual);
        }

        Road? outerB = TryAddScenicRoad("lake-trail", outerA is not null ? outerA.At(outerA.Length).Feet : mainTrail.At(mainTrail.Length).Feet, lakePos, roads, out Vector3 lakeActual);
        if (outerB is not null)
        {
            if (outerA is not null)
                junctions.Add(new RoadJunction("ridge-lake-fork", [new OnRoad(outerA, outerA.Length), new OnRoad(outerB, 0)]));
            else
                junctions.Add(new RoadJunction("shelter-lake-fork", [new OnRoad(mainTrail, mainTrail.Length), new OnRoad(outerB, 0)]));
            if (!places.Any(p => p.Name == LakeId))
                places.Add(new RoadPlace(LakeId, new OnRoad(outerB, outerB.Length)));
            ReplaceLandmarkPos(landmarks, LakeId, lakeActual);
        }

        Road? outerC = TryAddScenicRoad("coast-trail", outerB is not null ? outerB.At(outerB.Length).Feet : mainTrail.At(0).Feet, coastPos, roads, out Vector3 coastActual);
        if (outerC is not null)
        {
            if (outerB is not null)
                junctions.Add(new RoadJunction("lake-coast-fork", [new OnRoad(outerB, outerB.Length), new OnRoad(outerC, 0)]));
            else
                junctions.Add(new RoadJunction("outlook-coast-fork", [new OnRoad(mainTrail, 0), new OnRoad(outerC, 0)]));
            places.Add(new RoadPlace(CoastId, new OnRoad(outerC, outerC.Length)));
            ReplaceLandmarkPos(landmarks, CoastId, coastActual);
        }

        // Deduplicate junctions sharing identical road positions if fallback overlapped.
        Network = new RoadNetwork(roads, DedupeJunctions(junctions), places);
        Landmarks = landmarks;

        // Build continuous shuttle roads for the three living parties.
        CaravanRoad = BuildCaravanRoad(place, mainTrail, villageRoad, walledRoad, walledForkMetres);
        PatrolRoad = BuildPatrolRoad(place, mainTrail, walledRoad, walledForkMetres, outerA);
        BanditRoad = BuildBanditRoad(place, mainTrail, outerA, outerB, outerC, ridgeActual, lakeActual, coastActual);
    }

    internal RoadNetwork Network { get; }
    internal IslandOpenGround OpenGround { get; }
    internal IReadOnlyList<IslandLandmark> Landmarks { get; }

    internal Road CaravanRoad { get; }
    internal Road PatrolRoad { get; }
    internal Road BanditRoad { get; }

    internal IslandLandmark? FindLandmark(string id) => Landmarks.FirstOrDefault(l => string.Equals(l.Id, id, StringComparison.Ordinal));

    /// <summary>Terrain speed multiplier (0.45..1.0) and short human-readable terrain label at world (x, z).</summary>
    internal (double Factor, string Label) TerrainAt(double x, double z)
    {
        if (land.Trail?.Deck(x, z) is not null) return (1.0, "Bridge");
        WalkedSpot spot = land.At(x, z);
        if (spot.RoadShare > 0.35 || spot.PlaceShare > 0.45) return (1.0, "Road");
        double depth = IslandLand.LevelOf(spot.Land) - spot.Height;
        if (depth > 0.05) return (0.45, "River ford");
        if (spot.Slope > 0.25) return (0.55, "High ground");
        string country = land.Country(x, z);
        return country switch
        {
            "in woodland" or "in cold woodland" or "in wet hot country" => (0.72, "Woodland"),
            "in scrubland" or "on the tundra" => (0.80, "Scrubland"),
            "on bare rock" => (0.62, "Rocky ridge"),
            "on the beach" => (0.82, "Shore"),
            _ => (0.88, "Open ground"),
        };
    }

    /// <summary>Weather and daylight speed multiplier at the given hour of day and rainfall intensity.</summary>
    internal static (double Factor, string Label) WeatherAt(double hour, float rain)
    {
        double h = ((hour % 24) + 24) % 24;
        bool night = h < 5.5 || h >= 20.5;
        bool dusk = !night && (h < 7 || h >= 18.5);
        if (rain > 0) return night ? (0.62, "Stormy night") : (0.74, "Rain");
        if (night) return (0.78, "Night");
        if (dusk) return (0.90, "Dusk");
        return (1.0, "Clear");
    }

    /// <summary>Creates a read-only routing policy matching the player's current pace, daylight, and road knowledge.</summary>
    internal IslandFieldPolicy PolicyFor(double paceSpeedFactor, float rain, double baseSpeedMetresPerHour) =>
        new(this, paceSpeedFactor, rain, baseSpeedMetresPerHour);

    private Road BuildCaravanRoad(string place, Road mainTrail, Road? villageRoad, Road? walledRoad, double walledForkMetres)
    {
        List<Vector3> pts = [];
        if (villageRoad is not null)
        {
            for (int i = villageRoad.Points.Count - 1; i >= 0; i--) pts.Add(villageRoad.Points[i]);
        }
        else
        {
            pts.Add(mainTrail.At(mainTrail.Length).Feet);
        }

        if (walledRoad is not null)
        {
            int splitIdx = ClosestIndex(mainTrail.Points, mainTrail.At(walledForkMetres).Feet);
            for (int i = mainTrail.Points.Count - 1; i >= splitIdx; i--) AddUnique(pts, mainTrail.Points[i]);
            for (int i = 0; i < walledRoad.Points.Count; i++) AddUnique(pts, walledRoad.Points[i]);
        }
        else
        {
            for (int i = mainTrail.Points.Count - 1; i >= 0; i--) AddUnique(pts, mainTrail.Points[i]);
        }
        EnsureTwoPoints(pts, mainTrail);
        return new Road("caravan-shuttle", place, pts);
    }

    private Road BuildPatrolRoad(string place, Road mainTrail, Road? walledRoad, double walledForkMetres, Road? outerA)
    {
        List<Vector3> pts = [.. mainTrail.Points];
        if (outerA is not null)
            for (int i = 0; i < outerA.Points.Count; i++) AddUnique(pts, outerA.Points[i]);
        else if (walledRoad is not null)
        {
            int splitIdx = ClosestIndex(mainTrail.Points, mainTrail.At(walledForkMetres).Feet);
            pts = [.. mainTrail.Points.Take(splitIdx + 1)];
            for (int i = 0; i < walledRoad.Points.Count; i++) AddUnique(pts, walledRoad.Points[i]);
        }
        EnsureTwoPoints(pts, mainTrail);
        return new Road("watch-patrol", place, pts);
    }

    private Road BuildBanditRoad(string place, Road mainTrail, Road? outerA, Road? outerB, Road? outerC, Vector3 ridge, Vector3 lake, Vector3 coast)
    {
        List<Vector3> pts = [];
        if (outerA is not null)
        {
            for (int i = outerA.Points.Count - 1; i >= 0; i--) AddUnique(pts, outerA.Points[i]);
            // Prowl near the shelter end of mainTrail (last ~25%), then sweep toward the lake and coast.
            int from = Math.Max(0, mainTrail.Points.Count * 3 / 4);
            for (int i = mainTrail.Points.Count - 1; i >= from; i--) AddUnique(pts, mainTrail.Points[i]);
            for (int i = from; i < mainTrail.Points.Count; i++) AddUnique(pts, mainTrail.Points[i]);
            for (int i = 0; i < outerA.Points.Count; i++) AddUnique(pts, outerA.Points[i]);
        }
        if (outerB is not null)
            for (int i = 0; i < outerB.Points.Count; i++) AddUnique(pts, outerB.Points[i]);
        if (outerC is not null)
            for (int i = 0; i < outerC.Points.Count; i++) AddUnique(pts, outerC.Points[i]);
        if (pts.Count < 2)
        {
            AddUnique(pts, ridge);
            AddUnique(pts, lake);
            AddUnique(pts, coast);
        }
        EnsureTwoPoints(pts, mainTrail);
        return new Road("bandit-prowl", place, pts);
    }

    private Road? TryAddScenicRoad(string name, Vector3 from, Vector3 to, List<Road> roads, out Vector3 actualEnd)
    {
        Vector3[] line = SampleDryPolyline(from, to);
        actualEnd = line[^1];
        if (line.Length < 2 || Flat(line[0], line[^1]) < 40) return null;
        Road road = new(name, place, line);
        roads.Add(road);
        return road;
    }

    private Vector3[] SampleDryPolyline(Vector3 from, Vector3 to)
    {
        float dist = Flat(from, to);
        int steps = Math.Clamp((int)MathF.Ceiling(dist / 36f), 2, 48);
        List<Vector3> pts = [];
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            Vector3 probe = Vector3.Lerp(from, to, t);
            (double h, double level) = land.Walks(probe.X, probe.Z);
            if (level - h > IslandLand.Wades - 0.15)
            {
                // Nudge slightly sideways to hug dry ground when crossing a cove or deep bend.
                Vector2 dir = Flat(to - from) > 0.1f ? Vector2.Normalize(new(to.X - from.X, to.Z - from.Z)) : Vector2.UnitX;
                Vector2 side = new(-dir.Y, dir.X);
                bool found = false;
                for (float off = 28f; off <= 220f && !found; off += 28f)
                {
                    foreach (float sign in (float[])[1, -1])
                    {
                        float nx = probe.X + side.X * off * sign;
                        float nz = probe.Z + side.Y * off * sign;
                        (double nh, double nl) = land.Walks(nx, nz);
                        if (nl - nh <= 0.15)
                        {
                            probe = new(nx, (float)nh, nz);
                            found = true;
                            break;
                        }
                    }
                }
                if (!found) probe.Y = (float)Math.Max(h, level);
            }
            else
            {
                probe.Y = (float)h;
            }
            AddUnique(pts, probe);
        }
        return [.. pts];
    }

    private Vector3? PickDryLandmark(Vector3[] pool, Vector3 from, float minDist, float maxDist)
    {
        Vector3? best = null;
        float bestScore = float.PositiveInfinity;
        for (int i = 0; i < pool.Length; i++)
        {
            Vector3 p = pool[i];
            float d = Flat(p, from);
            if (d < minDist || d > maxDist) continue;
            (double h, double l) = land.Walks(p.X, p.Z);
            if (l - h > 0.1) continue;
            float score = MathF.Abs(d - (minDist + maxDist) * 0.42f);
            if (score < bestScore) (best, bestScore) = (p with { Y = (float)h }, score);
        }
        return best;
    }

    private Vector3 OffsetDry(Vector3 anchor, Vector3 offset, Vector3[]? avoid = null)
    {
        for (int attempt = 0; attempt < 16; attempt++)
        {
            float angle = attempt * MathF.Tau / 16f;
            float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
            Vector3 rot = new(offset.X * cos - offset.Z * sin, 0, offset.X * sin + offset.Z * cos);
            Vector3 cand = anchor + rot;
            double r = land.Grid.Radius - 120;
            if (Math.Abs(cand.X) > r || Math.Abs(cand.Z) > r) continue;
            (double h, double l) = land.Walks(cand.X, cand.Z);
            if (l - h > 0.05 || land.At(cand.X, cand.Z).Slope > 0.5) continue;
            if (avoid is not null && avoid.Any(a => Flat(a, cand) < 160)) continue;
            return new(cand.X, (float)h, cand.Z);
        }
        return land.On(anchor.X, anchor.Z);
    }

    private static void ReplaceLandmarkPos(List<IslandLandmark> list, string id, Vector3 pos)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Id == id)
            {
                list[i] = list[i] with { Position = pos };
                return;
            }
        }
    }

    private static List<RoadJunction> DedupeJunctions(List<RoadJunction> list)
    {
        List<RoadJunction> kept = [];
        List<(Road Road, double Metres)> used = [];
        foreach (RoadJunction j in list)
        {
            if (j.Links.Any(link => used.Any(u => u.Road == link.Road && Math.Abs(u.Metres - link.Metres) < 0.05)))
                continue;
            kept.Add(j);
            foreach (OnRoad link in j.Links) used.Add((link.Road, link.Metres));
        }
        return kept;
    }

    private static void AddUnique(List<Vector3> pts, Vector3 next)
    {
        if (pts.Count == 0 || Flat(pts[^1], next) > 0.5f) pts.Add(next);
    }

    private static void EnsureTwoPoints(List<Vector3> pts, Road fallback)
    {
        if (pts.Count >= 2) return;
        pts.Clear();
        pts.AddRange(fallback.Points);
    }

    private static int ClosestIndex(IReadOnlyList<Vector3> pts, Vector3 target)
    {
        int best = 0;
        float bestSq = float.PositiveInfinity;
        for (int i = 0; i < pts.Count; i++)
        {
            float d = Vector2.DistanceSquared(new(pts[i].X, pts[i].Z), new(target.X, target.Z));
            if (d < bestSq) (best, bestSq) = (i, d);
        }
        return best;
    }

    private static double NearestMetres(Road road, Vector3 point)
    {
        double best = 0;
        double bestSq = double.PositiveInfinity;
        double acc = 0;
        for (int i = 0; i + 1 < road.Points.Count; i++)
        {
            Vector3 a = road.Points[i], b = road.Points[i + 1];
            double dx = (double)b.X - a.X, dz = (double)b.Z - a.Z;
            double lenSq = dx * dx + dz * dz;
            double len = Math.Sqrt(lenSq);
            double t = lenSq > 0 ? Math.Clamp((((double)point.X - a.X) * dx + ((double)point.Z - a.Z) * dz) / lenSq, 0, 1) : 0;
            double ex = (double)point.X - (a.X + dx * t), ez = (double)point.Z - (a.Z + dz * t);
            double dSq = ex * ex + ez * ez;
            if (dSq < bestSq) (best, bestSq) = (acc + len * t, dSq);
            acc += len;
        }
        return Math.Clamp(best, 0, road.Length);
    }

    internal static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));
    private static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);
}

/// <summary>Coarse open-ground wrapper around <see cref="IslandLand"/> for <see cref="FieldNetwork"/>.</summary>
internal sealed class IslandOpenGround(IslandLand land, string place) : IOpenGround
{
    public string Place => place;
    public Vector2 Min => new(-(float)land.Grid.Radius + 96f, -(float)land.Grid.Radius + 96f);
    public Vector2 Max => new((float)land.Grid.Radius - 96f, (float)land.Grid.Radius - 96f);
    public double CellSize => 96.0;
    public double LocalCheckStep => 24.0;
    public ulong Revision => land.Seed + 1;

    public int SurfacesAt(double x, double z, Span<GroundSurface> buffer)
    {
        if (buffer.Length == 0) return 0;
        if (land.Trail?.Deck(x, z) is double deck)
        {
            buffer[0] = new GroundSurface(0, (float)deck, "road", Passable: true, CostFactor: 1.0);
            return 1;
        }
        WalkedSpot spot = land.Flat(x, z);
        double depth = IslandLand.LevelOf(spot.Land) - spot.Height;
        if (depth > IslandLand.Wades - 0.15)
        {
            buffer[0] = new GroundSurface(0, (float)spot.Height, "water", Passable: false, WhyNot: "deep water");
            return 1;
        }
        if (spot.RoadShare > 0.35 || spot.PlaceShare > 0.45)
        {
            buffer[0] = new GroundSurface(0, (float)spot.Height, "road", Passable: true, CostFactor: 1.0);
            return 1;
        }
        if (depth > 0.05)
        {
            buffer[0] = new GroundSurface(0, (float)spot.Height, "ford", Passable: true, CostFactor: 2.3);
            return 1;
        }
        string country = land.Country(x, z);
        (string kind, double factor) = country switch
        {
            "in woodland" or "in cold woodland" or "in wet hot country" => ("woodland", 1.38),
            "in scrubland" or "on the tundra" => ("scrub", 1.22),
            "on bare rock" => ("rock", 1.6),
            _ => ("grass", 1.12),
        };
        buffer[0] = new GroundSurface(0, (float)spot.Height, kind, Passable: true, CostFactor: factor);
        return 1;
    }
}

/// <summary>Read-only overland routing policy combining pace, daylight, weather, and terrain speed multipliers.</summary>
internal sealed class IslandFieldPolicy(
    IslandTravelGraph graph,
    double paceSpeedFactor,
    float rain,
    double baseSpeedMetresPerHour) : IFieldRoutePolicy
{
    public string ModeKey => "island-party";
    public double MaxSlopeRadians => 0.72;
    public double MaxStepUp => 18.0;
    public double MaxDrop => 18.0;
    public double MaxJoinElevationDiff => 8.0;

    public bool MayUseField(out string? whyNot)
    {
        whyNot = null;
        return true;
    }

    public bool MayUse(RouteLeg leg, out string? whyNot)
    {
        whyNot = null;
        return true;
    }

    public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
    {
        whyNot = null;
        return true;
    }

    public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment)
    {
        Vector3 spot = road.At(along, direction).Feet;
        (double terrainFactor, string terrainLabel) = graph.TerrainAt(spot.X, spot.Z);
        (double weatherFactor, string weatherLabel) = IslandTravelGraph.WeatherAt(moment, rain);
        double speed = Math.Max(180.0, baseSpeedMetresPerHour * paceSpeedFactor * terrainFactor * weatherFactor);
        double fatiguePerMetre = 0.012 * Math.Pow(paceSpeedFactor, 1.8) / Math.Max(0.45, terrainFactor);
        return new TravelCondition(
            speed,
            [new TravelCostRate("stamina", perMetre: fatiguePerMetre)],
            note: $"{terrainLabel} · {weatherLabel}");
    }

    public TravelCondition ExpectedFieldConditionAt(in GroundPoint point, double along, double moment, double? nextBoundaryMetres)
    {
        (double terrainFactor, string terrainLabel) = graph.TerrainAt(point.Feet.X, point.Feet.Z);
        (double weatherFactor, string weatherLabel) = IslandTravelGraph.WeatherAt(moment, rain);
        double speed = Math.Max(180.0, baseSpeedMetresPerHour * paceSpeedFactor * terrainFactor * weatherFactor);
        double fatiguePerMetre = 0.014 * Math.Pow(paceSpeedFactor, 1.8) / Math.Max(0.45, terrainFactor);
        return new TravelCondition(
            speed,
            [new TravelCostRate("stamina", perMetre: fatiguePerMetre)],
            untilMetres: nextBoundaryMetres,
            note: $"{terrainLabel} · {weatherLabel}");
    }

    public double Score(double duration, double distance, IReadOnlyList<TravelCost> costs) => duration;
}
