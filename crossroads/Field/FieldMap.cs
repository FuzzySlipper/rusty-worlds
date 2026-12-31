using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Roads;

namespace Crossroads.Field;

/// <summary>
/// The Crossroads W2b (#13148) proof valley: a road fork on the west bank, a short open field, a 2 m river running
/// right down the middle of coarse column cx = 10 ([40..44]) so one coarse cell spans both banks, a walker-only 1.0 m
/// timber footbridge, a muddy hollow, a stone road bridge at y = 3.5 m with a closable gate over a y = 0 m underpass,
/// an east-bank road branch, a steep bluff drop, and an unreachable moat-ringed island.
/// </summary>
internal static class FieldMap
{
    internal const string Place = "field";
    internal const string BridgeGate = "bridge-gate";
    internal const string Footbridge = "footbridge";

    internal const string StartPlace = "start";
    internal const string ForkPlace = "fork";
    internal const string StorePlace = "store";
    internal const string SouthBranchPlace = "south-branch";
    internal const string NorthCampPlace = "north-camp";
    internal const string WestPostPlace = "west-post";
    internal const string EastJunction = "east-junction";

    /// <summary>Off-road starting spot in the west meadow looking northeast over the fork, river, footbridge, and stone bridge.</summary>
    internal static readonly Vector3 PlayerStart = new(18f, 0f, 12f);
    internal const float PlayerStartYawDegrees = 58f;

    /// <summary>Off-road spot inside the y = 0 m underpass directly beneath the y = 3.5 m stone road bridge.</summary>
    internal static readonly Spot UnderpassSpot = new(Place, new(52f, 0f, -20f), Quaternion.Identity);

    /// <summary>Off-road spot in the north meadow reached by walking through the underpass.</summary>
    internal static readonly Spot NorthMeadowSpot = new(Place, new(52f, 0f, -34f), Quaternion.Identity);

    /// <summary>Legal grass spot on the moat-ringed island with no permitted bridge or ford.</summary>
    internal static readonly Spot IslandSpot = new(Place, new(72f, 0f, -38f), Quaternion.Identity);

    /// <summary>Raised shelf behind the 2.6 m bluff drop (used to prove steep drop refusal).</summary>
    internal static readonly Spot BluffTopSpot = new(Place, new(76f, 2.6f, 1f), Quaternion.Identity);

    /// <summary>
    /// West road: east from start (4,8) to fork (28,8), north to bridge-gate (28,-20, 52 m), up the ramp across the
    /// y = 3.5 m stone bridge over river + underpass to east-junction (64,-20, 88 m), and east to store (76,-20, 100 m).
    /// </summary>
    internal static readonly Road WestRoad = new(
        "the west road",
        Place,
        [
            new(4, 0, 8),
            new(28, 0, 8),
            new(28, 0, -20),
            new(36, 3.5f, -20),
            new(56, 3.5f, -20),
            new(64, 0, -20),
            new(76, 0, -20),
        ],
        new Gate(BridgeGate, 52));

    /// <summary>East-bank road branch running north along the right bank from south-branch (64,12) through east-junction (64,-20) to north-camp (64,-40).</summary>
    internal static readonly Road EastBranch = new(
        "the east branch",
        Place,
        [
            new(64, 0, 12),
            new(64, 0, -20),
            new(64, 0, -40),
        ]);

    /// <summary>Short side lane forking south from the west-bank fork (28,8) to west-post (28,18).</summary>
    internal static readonly Road SouthLane = new(
        "the south lane",
        Place,
        [
            new(28, 0, 8),
            new(28, 0, 18),
        ]);

    /// <summary>Permanent read-only road network for the valley (W2a works on this alone without touching open ground).</summary>
    internal static readonly RoadNetwork Network = new(
        [WestRoad, EastBranch, SouthLane],
        [
            new RoadJunction(ForkPlace, [new OnRoad(WestRoad, 24), new OnRoad(SouthLane, 0)]),
            new RoadJunction(EastJunction, [new OnRoad(WestRoad, 88), new OnRoad(EastBranch, 32)]),
        ],
        [
            new RoadPlace(StartPlace, new OnRoad(WestRoad, 0)),
            new RoadPlace(ForkPlace, new OnRoad(WestRoad, 24)),
            new RoadPlace(StorePlace, new OnRoad(WestRoad, WestRoad.Length)),
            new RoadPlace(SouthBranchPlace, new OnRoad(EastBranch, 0)),
            new RoadPlace(NorthCampPlace, new OnRoad(EastBranch, EastBranch.Length)),
            new RoadPlace(WestPostPlace, new OnRoad(SouthLane, SouthLane.Length)),
        ]);

    /// <summary>Walker-only 1.0 m narrow timber footbridge spanning the river-cut coarse column cx = 10 ([40..44]) at z = 4.</summary>
    internal static readonly FieldCrossing NarrowFootbridge = new(
        name: Footbridge,
        approachA: new(39.5f, 0f, 4f),
        approachB: new(44.5f, 0f, 4f),
        width: 1.0,
        layerA: 0,
        layerB: 0,
        midpoint: new(42f, 0.15f, 4f),
        crossingLayer: 0,
        kind: "narrow-path",
        costFactor: 1.05,
        areaId: 101);

    internal static readonly Vector3 Min = new(0, -1, -48), Max = new(84, 8, 24);

    internal static readonly Color
        Grass = new(.25f, .37f, .19f, 1),
        Meadow = new(.30f, .42f, .21f, 1),
        Track = new(.47f, .40f, .29f, 1),
        NarrowTrack = new(.55f, .47f, .34f, 1),
        Water = new(.13f, .31f, .48f, 1),
        Mud = new(.26f, .21f, .14f, 1),
        Stone = new(.54f, .53f, .50f, 1),
        DarkStone = new(.38f, .38f, .37f, 1),
        Timber = new(.45f, .31f, .18f, 1),
        GateRed = new(.68f, .20f, .16f, 1),
        Hedge = new(.18f, .28f, .14f, 1),
        RouteGold = new(.95f, .78f, .20f, 1),
        TravellerCyan = new(.20f, .82f, .92f, 1),
        BeaconCrimson = new(.88f, .24f, .24f, 1),
        StorePlaster = new(.68f, .62f, .50f, 1);

    /// <summary>Gate leaf bar drawn across the stone bridge approach when bridge-gate is shut.</summary>
    internal static readonly Box BridgeGateLeaf = Solid(new(28.3f, 0f, -21.4f), new(28.7f, 1.4f, -18.6f), GateRed);

    /// <summary>Timber footbridge planks drawn across the river at z = 4 when the footbridge is intact.</summary>
    internal static readonly Box FootbridgePlanks = Solid(new(39.4f, -0.05f, 3.5f), new(44.6f, 0.14f, 4.5f), Timber);

    internal static readonly Box[] StaticBoxes = BuildBoxes();

    private static Box[] BuildBoxes()
    {
        List<Box> boxes =
        [
            // West bank meadow (x: 0..41) & East bank meadow (x: 43..84) around the sunken river channel.
            Solid(new(0, -0.6f, -48), new(41, 0, 24), Grass),
            // East bank south of moat (z: -30..24), west of moat (x: 43..64, z: -48..-30), east of moat (x: 80..84), north of moat (z: -48..-46).
            Solid(new(43, -0.6f, -30), new(84, 0, 24), Meadow),
            Solid(new(43, -0.6f, -48), new(64, 0, -30), Meadow),
            Solid(new(80, -0.6f, -48), new(84, 0, -30), Meadow),
            Solid(new(64, -0.6f, -48), new(80, 0, -46), Meadow),
            // Unreachable green island inside the moat (x: 68..76, z: -42..-34) with a stone cairn.
            Solid(new(68, -0.6f, -42), new(76, 0, -34), Grass),
            Solid(new(71.4f, 0, -38.6f), new(72.6f, 2.8f, -37.4f), Stone),

            // River bed & water surface (x: 41..43, z: -48..24) plus moat water around the island.
            Solid(new(41, -0.8f, -48), new(43, -0.22f, 24), Water),
            Solid(new(64, -0.8f, -46), new(68, -0.22f, -30), Water),
            Solid(new(76, -0.8f, -46), new(80, -0.22f, -30), Water),
            Solid(new(68, -0.8f, -34), new(76, -0.22f, -30), Water),
            Solid(new(68, -0.8f, -46), new(76, -0.22f, -42), Water),

            // Boundary hedges around the valley.
            Solid(new(-0.5f, 0, -48), new(0, 2, 24), Hedge),
            Solid(new(84, 0, -48), new(84.5f, 2, 24), Hedge),
            Solid(new(0, 0, -48.5f), new(84, 2, -48), Hedge),
            Solid(new(0, 0, 24), new(84, 2, 24.5f), Hedge),

            // Muddy hollow on the east bank (x: 49..57, z: 4..10).
            Solid(new(49, -0.05f, 4), new(57, 0.03f, 10), Mud),

            // Steep 2.6 m rocky bluff shelf on the far east (x: 72..80, z: -4..6).
            Solid(new(72, 0, -4), new(80, 2.6f, 6), DarkStone),

            // West road (start -> fork -> bridge-gate) and south lane.
            Solid(new(3, -0.1f, 6.8f), new(29.2f, 0.03f, 9.2f), Track),
            Solid(new(26.8f, -0.1f, -21.2f), new(29.2f, 0.03f, 9.2f), Track),
            Solid(new(26.8f, -0.1f, 9.2f), new(29.2f, 0.03f, 19), Track),
            // Narrow footpath approach on west & east banks to footbridge at z = 4.
            Solid(new(29.2f, -0.05f, 3.5f), new(39.6f, 0.03f, 4.5f), NarrowTrack),
            Solid(new(44.4f, -0.05f, 3.5f), new(48.8f, 0.03f, 4.5f), NarrowTrack),
            // Underpass cobble path along x = 52 beneath the stone road bridge.
            Solid(new(50.5f, -0.05f, -35), new(53.5f, 0.03f, -6), DarkStone),

            // East-bank road branch (south-branch -> east-junction -> north-camp) and store spur.
            Solid(new(62.8f, -0.1f, -41), new(65.2f, 0.03f, 13), Track),
            Solid(new(64, -0.1f, -21.2f), new(77, 0.03f, -18.8f), Track),

            // Store building at (76, -20).
            Solid(new(77.2f, 0, -22.2f), new(81.5f, 3.2f, -17.8f), StorePlaster),
            Solid(new(77.0f, 3.2f, -22.5f), new(81.7f, 3.7f, -17.5f), Timber),

            // Stone bridge deck at y = 3.5 m (slab 3.1..3.5 -> 3.1 m headroom over the y = 0 underpass!).
            Solid(new(36, 3.1f, -21.6f), new(56, 3.5f, -18.4f), Stone),
            // Low parapets on the bridge deck.
            Solid(new(36, 3.5f, -21.6f), new(56, 4.2f, -21.2f), DarkStone),
            Solid(new(36, 3.5f, -18.8f), new(56, 4.2f, -18.4f), DarkStone),
            // Bridge piers flanking river (x=37..39, 45..47) and underpass (x=47..48, 56..58) — leaving x=48..56 clear!
            Solid(new(36, 0, -21.6f), new(38.5f, 3.1f, -18.4f), DarkStone),
            Solid(new(45.5f, 0, -21.6f), new(48.0f, 3.1f, -18.4f), DarkStone),
            Solid(new(56.0f, 0, -21.6f), new(58.0f, 3.1f, -18.4f), DarkStone),
            // Gate posts at bridge-gate (x = 28.5, z = -20).
            Solid(new(28.0f, 0, -22.2f), new(29.0f, 2.2f, -21.4f), DarkStone),
            Solid(new(28.0f, 0, -18.6f), new(29.0f, 2.2f, -17.8f), DarkStone),
            // Signpost at the fork (28, 8).
            Solid(new(26.2f, 0, 9.6f), new(26.6f, 2.4f, 10.0f), Timber),
            Solid(new(26.1f, 1.9f, 9.2f), new(27.6f, 2.25f, 10.1f), NarrowTrack),
        ];

        // Stepped walkable stone bridge ramps: west ramp x = 28..36 (y = 0 -> 3.5), east ramp x = 56..64 (y = 3.5 -> 0).
        const int steps = 12;
        for (int i = 0; i < steps; i++)
        {
            float h = 3.5f * (i + 1) / steps;
            float wx0 = 28f + 8f * i / steps;
            float wx1 = 28f + 8f * (i + 1) / steps;
            boxes.Add(Solid(new(wx0, 0, -21.4f), new(wx1, h, -18.6f), Stone));

            float ex0 = 64f - 8f * (i + 1) / steps;
            float ex1 = 64f - 8f * i / steps;
            boxes.Add(Solid(new(ex0, 0, -21.4f), new(ex1, h, -18.6f), Stone));

            // The deck's parapets go on down beside the ramps, so that nobody steps onto the bridge behind its gate.
            foreach ((float z0, float z1) in (ReadOnlySpan<(float, float)>)[(-21.6f, -21.4f), (-18.6f, -18.4f)])
            {
                if (wx1 > 29f) boxes.Add(Solid(new(MathF.Max(wx0, 29f), 0, z0), new(wx1, h + .7f, z1), DarkStone));
                boxes.Add(Solid(new(ex0, 0, z0), new(ex1, h + .7f, z1), DarkStone));
            }
        }

        return [.. boxes];
    }

    internal static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) * 0.5f, max - min, color);
}

/// <summary>
/// Read-only coarse terrain description of the Crossroads <c>field</c> valley (no fine voxel loading required).
/// </summary>
internal sealed class FieldTerrain : IOpenGround
{
    private readonly FieldCrossing[] crossings = [FieldMap.NarrowFootbridge];
    private readonly FieldArea[] areas;
    private ulong revision;

    internal FieldTerrain(bool footbridgeAreaClosed = false)
    {
        areas =
        [
            new FieldArea(101, new(40.2f, -0.5f, 3.4f), new(43.8f, 1.5f, 4.6f), closed: footbridgeAreaClosed, reason: "footbridge washed out"),
        ];
    }

    public string Place => FieldMap.Place;
    public Vector2 Min => new(0, -48);
    public Vector2 Max => new(84, 24);
    public double CellSize => 4.0;
    public double LocalCheckStep => 0.5;
    public ulong Revision => revision;
    public IReadOnlyList<FieldCrossing> Crossings => crossings;
    public IReadOnlyList<FieldArea> Areas => areas;

    internal void SetFootbridgeAreaClosed(bool closed)
    {
        if (areas[0].Closed == closed) return;
        areas[0] = new FieldArea(101, new(40.2f, -0.5f, 3.4f), new(43.8f, 1.5f, 4.6f), closed: closed, reason: "footbridge washed out");
        revision++;
    }

    public int SurfacesAt(double x, double z, Span<GroundSurface> buffer)
    {
        // Stone bridge piers block ground level immediately beside the underpass (x=36..38.5, 45.5..48, 56..58, z=-21.6..-18.4).
        bool inBridgeZ = z >= -21.6 && z <= -18.4;
        bool inPier = inBridgeZ && ((x >= 36.0 && x <= 38.5) || (x >= 45.5 && x <= 48.0) || (x >= 56.0 && x <= 58.0));
        bool onBridgeDeck = inBridgeZ && x >= 36.0 && x <= 56.0;
        bool inUnderpass = inBridgeZ && x > 48.0 && x < 56.0;
        bool inWestRamp = inBridgeZ && x >= 28.0 && x < 36.0;
        bool inEastRamp = inBridgeZ && x > 58.0 && x <= 64.0;

        // River channel (x in [41, 43], strictly inside coarse cell cx = 10 [40..44]!).
        bool inRiver = x >= 41.0 && x <= 43.0;

        // Unreachable island moat around x in [68..76], z in [-42..-34].
        bool inMoatOuter = x >= 64.0 && x <= 80.0 && z >= -46.0 && z <= -30.0;
        bool onIsland = x >= 68.0 && x <= 76.0 && z >= -42.0 && z <= -34.0;
        bool inMoat = inMoatOuter && !onIsland;

        // Store building footprint.
        bool inStoreBuilding = x >= 77.2 && x <= 81.5 && z >= -22.2 && z <= -17.8;

        int written = 0;

        // Layer 0: Ground / underpass / water / bluff / ramps.
        if (inStoreBuilding)
        {
            buffer[written++] = new GroundSurface(0, 0f, "building", Passable: false, WhyNot: "store wall");
        }
        else if (inPier)
        {
            buffer[written++] = new GroundSurface(0, 0f, "pier", Passable: false, WhyNot: "bridge pier");
        }
        else if (inRiver || inMoat)
        {
            buffer[written++] = new GroundSurface(0, -0.5f, "water", Passable: false, WhyNot: "deep water");
        }
        else if (inUnderpass)
        {
            buffer[written++] = new GroundSurface(0, 0f, "underpass", Passable: true, CostFactor: 1.0);
        }
        else if (inWestRamp)
        {
            float y = (float)(3.5 * (x - 28.0) / 8.0);
            buffer[written++] = new GroundSurface(0, y, "ramp", Passable: true, CostFactor: 1.2);
        }
        else if (inEastRamp)
        {
            float y = (float)(3.5 * (64.0 - x) / 6.0);
            buffer[written++] = new GroundSurface(0, y, "ramp", Passable: true, CostFactor: 1.2);
        }
        else if (x >= 72.0 && x <= 80.0 && z >= -4.0 && z <= 6.0)
        {
            buffer[written++] = new GroundSurface(0, 2.6f, "bluff", Passable: true, CostFactor: 1.2);
        }
        else if (x >= 49.0 && x <= 57.0 && z >= 4.0 && z <= 10.0)
        {
            buffer[written++] = new GroundSurface(0, 0f, "mud", Passable: true, CostFactor: 3.0);
        }
        else
        {
            buffer[written++] = new GroundSurface(0, 0f, "field", Passable: true, CostFactor: 1.0);
        }

        // Layer 1: Elevated stone bridge deck at y = 3.5 m (distinct layer above river and underpass!).
        if (onBridgeDeck)
            buffer[written++] = new GroundSurface(1, 3.5f, "bridge", Passable: true, CostFactor: 1.0);

        return written;
    }

    public bool AllowsLocalStep(in GroundPoint from, in GroundPoint to, out string? whyNot)
    {
        // Bridge deck (Layer 1) has solid stone parapets on its north/south sides: only leave/enter along X via ramps.
        if (from.Layer == 1 && to.Layer != 1 && MathF.Abs(from.Feet.Y - to.Feet.Y) > 0.75f)
        {
            whyNot = "bridge parapet blocks stepping off the deck";
            return false;
        }
        if (to.Layer == 1 && from.Layer != 1 && MathF.Abs(from.Feet.Y - to.Feet.Y) > 0.75f)
        {
            whyNot = "cannot climb bridge from below";
            return false;
        }
        // So have the ramps, from the gate posts up: one gets onto them at their foot only.
        if (from.Kind == "ramp" && Beside(to.Feet) || to.Kind == "ramp" && Beside(from.Feet))
        {
            whyNot = "ramp parapet blocks stepping on from the side";
            return false;
        }
        whyNot = null;
        return true;

        static bool Beside(Vector3 feet) => feet.Z is < -21.6f or > -18.4f;
    }
}
