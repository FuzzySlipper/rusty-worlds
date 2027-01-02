using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace Crossroads.Yard;

/// <summary>
/// Geometry and landmarks for the Minds 4 farmyard (reusable in Minds 5 for raiders vs village watch from the north hill)
/// and the moonlit road at night for the wolves + companion scenario.
/// </summary>
internal static class YardMap
{
    // Farmyard dimensions.
    internal const float HalfX = 12f, HalfZ = 11f, WallHeight = 2.4f, WallThick = .6f;
    internal const float GateHalfWidth = 1.6f;

    internal static readonly Vector3 PlayerStart = new(0, 0, 7.2f);
    internal static readonly Vector3 RoadPlayerStart = new(0, 0, 7.6f);
    internal static readonly Vector3 HillPlayerStart = new(0f, 3.6f, -16.5f);
    internal const float HillPlayerYawDegrees = 180f;
    internal const float NearFarLeaveDistance = 26f, NearFarReturnDistance = 23f;
    internal static readonly Vector3 YardCenter = Vector3.Zero;
    internal static readonly Vector3 GateCenter = new(0, 0, HalfZ);
    internal static readonly Vector3 OutsideGate = new(0, 0, HalfZ + 4.5f);
    internal static readonly Vector3 WellCenter = new(3.8f, 0, 3.2f);
    internal static readonly Vector3 CartCenter = new(5.6f, 0, -1.6f);
    internal static readonly Vector3 BarnMin = new(-8.2f, 0, -5.6f);
    internal static readonly Vector3 BarnMax = new(-4.4f, 4.0f, 2.0f);

    /// <summary>Spots around the stone well where yielded raiders sit bound once the village watch holds the yard.</summary>
    internal static readonly Vector3[] WellBoundSpots =
    [
        new(WellCenter.X - 1.25f, 0f, WellCenter.Z + .35f),
        new(WellCenter.X - .45f, 0f, WellCenter.Z + 1.30f),
        new(WellCenter.X + 1.25f, 0f, WellCenter.Z + .35f),
        new(WellCenter.X - 1.20f, 0f, WellCenter.Z - .95f),
    ];

    /// <summary>Post-fight watch guard spots in the settled yard aftermath.</summary>
    internal static readonly Vector3[] WatchAftermathSpots =
    [
        new(WellCenter.X - 2.6f, 0f, WellCenter.Z + 1.0f),
        new(-1.1f, 0f, HalfZ - 1.6f),
        new(1.1f, 0f, HalfZ - 1.6f),
        new(WellCenter.X + 2.1f, 0f, WellCenter.Z + 1.5f),
    ];

    /// <summary>Overhead camera pose looking down into the farmyard (V view).</summary>
    internal static readonly CameraPose FarmyardOverhead = new(new Vector3(0f, 18.5f, 7.5f), -68f, 0f);

    /// <summary>Overhead camera pose looking down at the moonlit road (V view).</summary>
    internal static readonly CameraPose RoadOverhead = new(new Vector3(0f, 19.0f, 8.0f), -67f, 0f);

    // Palette — farmyard (daylight timber, dirt, grass, stone).
    private static readonly Color
        Dirt = new(.45f, .38f, .28f, 1),
        Grass = new(.26f, .38f, .19f, 1),
        StoneWall = new(.52f, .50f, .46f, 1),
        Timber = new(.40f, .27f, .16f, 1),
        DarkTimber = new(.26f, .18f, .11f, 1),
        BarnRed = new(.48f, .19f, .14f, 1),
        RoofSlate = new(.24f, .22f, .21f, 1),
        WellStone = new(.46f, .46f, .45f, 1),
        WaterDark = new(.12f, .20f, .26f, 1),
        Iron = new(.30f, .31f, .34f, 1);

    // Palette — moonlit road at night.
    private static readonly Color
        NightRoad = new(.22f, .23f, .26f, 1),
        NightVerge = new(.10f, .15f, .11f, 1),
        TreeTrunk = new(.18f, .13f, .09f, 1),
        PineCrown = new(.08f, .16f, .10f, 1),
        MileStone = new(.34f, .35f, .38f, 1);

    /// <summary>Solid static boxes for the farmyard (barn, cart, well, perimeter walls with south gate opening, north overlook hill).</summary>
    internal static Box[] FarmyardBoxes { get; } = BuildFarmyard();

    /// <summary>Solid static boxes for the dark moonlit road and flanking woodline trunks.</summary>
    internal static Box[] RoadBoxes { get; } = BuildRoad();

    /// <summary>Initial spawn placements for the four raiders in the farmyard (reusable by Minds 5).</summary>
    internal static readonly (ulong Id, string Name, YardFighterSpec Spec, Vector3 Feet, float Yaw, bool IsLeader)[] RaiderSpawns =
    [
        (101, "leader", YardDefinitions.RaiderLeader, new Vector3(0.4f, 0, -1.6f), MathF.PI, true),
        (102, "raider-2", YardDefinitions.RaiderMelee, new Vector3(2.4f, 0, -3.4f), MathF.PI, false),
        // Starts tucked on the far north-west corner behind the barn: cannot see player directly until leader calls out.
        (103, "raider-3", YardDefinitions.RaiderMelee, new Vector3(-6.4f, 0, -7.2f), MathF.PI * .75f, false),
        (104, "archer", YardDefinitions.RaiderArcher, new Vector3(4.6f, 0, -6.2f), MathF.PI, false),
    ];

    /// <summary>Initial spawn placements for the four village watch holding the south gate in Minds 5.</summary>
    internal static readonly (ulong Id, string Name, YardFighterSpec Spec, Vector3 Feet, float Yaw, bool IsLeader)[] WatchSpawns =
    [
        (301, "watch-leader", YardDefinitions.WatchLeader, new Vector3(0.0f, 0, 5.4f), 0f, true),
        (302, "watch-2", YardDefinitions.WatchMelee, new Vector3(-2.4f, 0, 6.2f), 0f, false),
        (303, "watch-3", YardDefinitions.WatchMelee, new Vector3(2.2f, 0, 6.6f), 0f, false),
        (304, "watch-4", YardDefinitions.WatchMelee, new Vector3(-0.3f, 0, 8.6f), 0f, false),
    ];

    /// <summary>Initial spawn placements for the companion and three wolves on the night road.</summary>
    internal static readonly (ulong Id, string Name, YardFighterSpec Spec, Vector3 Feet, float Yaw, bool IsCompanion)[] RoadSpawns =
    [
        (YardDefinitions.CompanionNumericId, "companion", YardDefinitions.Companion, new Vector3(1.6f, 0, 6.2f), 0f, true),
        // Wolf 1 stands openly on the road ahead and spots the player directly.
        (201, "wolf-1", YardDefinitions.Wolf, new Vector3(0.0f, 0, -1.8f), MathF.PI, false),
        // Wolves 2 and 3 begin in the dark grass behind roadside tree trunks, out of direct line of sight until wolf-1 howls.
        (202, "wolf-2", YardDefinitions.Wolf, new Vector3(-7.0f, 0, -4.6f), MathF.PI * .8f, false),
        (203, "wolf-3", YardDefinitions.Wolf, new Vector3(7.0f, 0, -4.2f), -MathF.PI * .8f, false),
    ];

    /// <summary>Gate bounding box used for both solid collision and line-of-sight checks while shut.</summary>
    internal static readonly Vector3 GateMin = new(-GateHalfWidth, 0f, HalfZ - .35f);
    internal static readonly Vector3 GateMax = new(GateHalfWidth, 2.3f, HalfZ + .35f);

    /// <summary>Dynamic collision obstacle for the player when the farmyard gate is shut.</summary>
    internal static CharacterObstacle ShutGateObstacle => new(
        9001,
        new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One),
        GateMin,
        GateMax,
        true,
        Vector3.Zero,
        Vector3.Zero);

    /// <summary>Checks whether a line segment intersects the shut gate box.</summary>
    internal static bool SegmentHitsShutGate(Vector3 from, Vector3 to)
    {
        Vector3 dir = to - from;
        float tMin = 0f, tMax = 1f;
        if (!Slab(from.X, dir.X, GateMin.X, GateMax.X, ref tMin, ref tMax)) return false;
        if (!Slab(from.Y, dir.Y, GateMin.Y, GateMax.Y, ref tMin, ref tMax)) return false;
        if (!Slab(from.Z, dir.Z, GateMin.Z, GateMax.Z, ref tMin, ref tMax)) return false;
        return tMax >= tMin;

        static bool Slab(float origin, float d, float min, float max, ref float t0, ref float t1)
        {
            if (MathF.Abs(d) < 1e-6f) return origin >= min && origin <= max;
            float inv = 1f / d;
            float a = (min - origin) * inv;
            float b = (max - origin) * inv;
            if (a > b) (a, b) = (b, a);
            t0 = MathF.Max(t0, a);
            t1 = MathF.Min(t1, b);
            return t1 >= t0;
        }
    }

    /// <summary>Whether a point lies inside the playable arena for the given scenario.</summary>
    internal static bool InBounds(YardScenario scenario, Vector3 feet, bool gateOpen)
    {
        if (scenario == YardScenario.Wolves)
            return feet.X >= -14.5f && feet.X <= 14.5f && feet.Z >= -17.5f && feet.Z <= 15.5f;
        if (feet.X < -HalfX + .5f || feet.X > HalfX - .5f || feet.Z < -HalfZ + .5f) return false;
        if (feet.Z <= HalfZ - .5f) return true;
        return gateOpen && MathF.Abs(feet.X) <= GateHalfWidth - .25f && feet.Z <= HalfZ + 6.5f;
    }

    private static Box[] BuildFarmyard()
    {
        List<Box> boxes =
        [
            // Ground: grassy surroundings (extending far north behind the overlook ridge for walking across the near/far border) + packed-dirt farmyard floor.
            new(new(0, -.55f, -14f), new(80, 1.0f, 100), Grass),
            new(new(0, -.49f, 0), new(HalfX * 2f, 1.0f, HalfZ * 2f), Dirt),
            // Approach road leading out through the south gate.
            new(new(0, -.48f, HalfZ + 5f), new(4.4f, 1.0f, 10.5f), Dirt),

            // Perimeter walls: west, east, north, and south split around the gate opening.
            new(new(-HalfX - WallThick / 2, WallHeight / 2, 0), new(WallThick, WallHeight, HalfZ * 2 + WallThick), StoneWall),
            new(new(HalfX + WallThick / 2, WallHeight / 2, 0), new(WallThick, WallHeight, HalfZ * 2 + WallThick), StoneWall),
            new(new(0, WallHeight / 2, -HalfZ - WallThick / 2), new(HalfX * 2 + WallThick * 2, WallHeight, WallThick), StoneWall),
            // South wall left & right of gate opening ([-12, -1.6] and [1.6, 12]).
            new(new(-(HalfX + GateHalfWidth) / 2, WallHeight / 2, HalfZ + WallThick / 2), new(HalfX - GateHalfWidth + WallThick, WallHeight, WallThick), StoneWall),
            new(new((HalfX + GateHalfWidth) / 2, WallHeight / 2, HalfZ + WallThick / 2), new(HalfX - GateHalfWidth + WallThick, WallHeight, WallThick), StoneWall),
            // Gate lintel & side posts.
            new(new(-GateHalfWidth - .14f, 1.35f, HalfZ), new(.28f, 2.7f, .34f), DarkTimber),
            new(new(GateHalfWidth + .14f, 1.35f, HalfZ), new(.28f, 2.7f, .34f), DarkTimber),
            new(new(0, 2.68f, HalfZ), new(GateHalfWidth * 2 + .65f, .28f, .36f), DarkTimber),

            // Barn on the west side with a real flanking corridor behind it (west of X = -8.2 and north of Z = -5.6).
            new(new((BarnMin.X + BarnMax.X) / 2, 1.85f, (BarnMin.Z + BarnMax.Z) / 2), new(BarnMax.X - BarnMin.X, 3.7f, BarnMax.Z - BarnMin.Z), BarnRed),
            new(new((BarnMin.X + BarnMax.X) / 2, 3.95f, (BarnMin.Z + BarnMax.Z) / 2), new(BarnMax.X - BarnMin.X + .5f, .55f, BarnMax.Z - BarnMin.Z + .5f), RoofSlate),
            new(new((BarnMin.X + BarnMax.X) / 2, 4.45f, (BarnMin.Z + BarnMax.Z) / 2), new(BarnMax.X - BarnMin.X - 1.1f, .55f, BarnMax.Z - BarnMin.Z + .3f), RoofSlate),
            // Barn door framing on the east face.
            new(new(BarnMax.X + .05f, 1.2f, -1.8f), new(.12f, 2.4f, 1.8f), DarkTimber),

            // Timber farm cart on the east side.
            new(new(CartCenter.X, .85f, CartCenter.Z), new(1.7f, .55f, 2.5f), Timber),
            new(new(CartCenter.X - .78f, 1.28f, CartCenter.Z), new(.14f, .38f, 2.5f), DarkTimber),
            new(new(CartCenter.X + .78f, 1.28f, CartCenter.Z), new(.14f, .38f, 2.5f), DarkTimber),
            new(new(CartCenter.X, 1.28f, CartCenter.Z - 1.18f), new(1.7f, .38f, .14f), DarkTimber),
            new(new(CartCenter.X - .92f, .42f, CartCenter.Z - .75f), new(.16f, .84f, .84f), DarkTimber),
            new(new(CartCenter.X + .92f, .42f, CartCenter.Z - .75f), new(.16f, .84f, .84f), DarkTimber),
            new(new(CartCenter.X - .92f, .42f, CartCenter.Z + .75f), new(.16f, .84f, .84f), DarkTimber),
            new(new(CartCenter.X + .92f, .42f, CartCenter.Z + .75f), new(.16f, .84f, .84f), DarkTimber),
            new(new(CartCenter.X - .45f, .62f, CartCenter.Z + 1.85f), new(.12f, .12f, 1.3f), Timber),
            new(new(CartCenter.X + .45f, .62f, CartCenter.Z + 1.85f), new(.12f, .12f, 1.3f), Timber),

            // Stone well in the southeast yard.
            new(new(WellCenter.X, .48f, WellCenter.Z), new(1.45f, .96f, 1.45f), WellStone),
            new(new(WellCenter.X, .98f, WellCenter.Z), new(1.05f, .06f, 1.05f), WaterDark),
            new(new(WellCenter.X - .62f, 1.45f, WellCenter.Z), new(.14f, 1.5f, .14f), DarkTimber),
            new(new(WellCenter.X + .62f, 1.45f, WellCenter.Z), new(.14f, 1.5f, .14f), DarkTimber),
            new(new(WellCenter.X, 2.22f, WellCenter.Z), new(1.75f, .24f, 1.35f), RoofSlate),
            new(new(WellCenter.X, 1.62f, WellCenter.Z), new(1.25f, .10f, .10f), Iron),

            // Overlook hill ridge north of the yard for Minds 5's hill watchpoint, with walkable north-side grass terraces down to the heath.
            new(new(0, 1.8f, -17.75f), new(28f, 3.6f, 9.5f), Grass),
            // Low flank cairn markers at the overlook ridge edges (framing the view without blocking sightlines).
            new(new(-6.8f, 3.95f, -13.6f), new(.65f, .70f, .65f), StoneWall),
            new(new(6.8f, 3.95f, -13.6f), new(.65f, .70f, .65f), StoneWall),
        ];
        // Twelve gentle 0.30m walkable terraces descending north from Z = -22.5 down to ground level (Y = 0) at Z = -34.5.
        for (int step = 1; step <= 11; step++)
        {
            float h = 3.6f - step * .30f;
            float z = -22.5f - (step - .5f) * 1.0f;
            boxes.Add(new(new(0, h / 2f, z), new(28f, h, 1.05f), Grass));
        }
        return [.. boxes];
    }

    private static Box[] BuildRoad()
    {
        List<Box> boxes =
        [
            // Dark grassy verges and moonlit gravel road.
            new(new(0, -.55f, 0), new(56, 1.0f, 56), NightVerge),
            new(new(0, -.49f, 0), new(8.4f, 1.0f, 44f), NightRoad),
            // Low roadside milestone marker.
            new(new(-4.5f, .45f, 3.0f), new(.45f, .9f, .45f), MileStone),
        ];

        // Pine trees forming the woodline on both sides — including screening trunks directly between the player and flanking wolves!
        (float X, float Z, float Radius, float Height)[] trees =
        [
            // Occluding roadside trunks directly on the sightlines between player (0, 7.6) and wolf-2 (-7, -4.6) / wolf-3 (7, -4.2).
            (-4.2f, 0.3f, 1.05f, 4.6f),
            (4.2f, 0.5f, 1.05f, 4.6f),
            // Flanking woodline trunks north & south.
            (-6.8f, 4.2f, .75f, 4.2f),
            (6.8f, 4.6f, .75f, 4.2f),
            (-7.8f, -9.0f, .80f, 4.5f),
            (7.8f, -8.5f, .80f, 4.5f),
            (-10.8f, -1.0f, .85f, 5.0f),
            (10.8f, -0.5f, .85f, 5.0f),
            (-11.2f, -6.5f, .85f, 4.8f),
            (11.2f, -6.0f, .85f, 4.8f),
            (-11.0f, 5.8f, .85f, 4.6f),
            (11.0f, 6.2f, .85f, 4.6f),
        ];
        foreach ((float x, float z, float radius, float height) in trees)
        {
            boxes.Add(new(new(x, height / 2f, z), new(radius * 1.15f, height, radius * 1.15f), TreeTrunk));
            boxes.Add(new(new(x, height + .8f, z), new(radius * 2.8f, 2.0f, radius * 2.8f), PineCrown));
        }

        return [.. boxes];
    }
}

/// <summary>Blocks the farmyard gate cells on the Engine <see cref="WalkGrid"/> while the gate is shut.</summary>
internal sealed class YardGateCells : IGridCells
{
    private bool shut = true;

    public ulong Revision { get; private set; } = 1;

    internal bool Shut
    {
        get => shut;
        set
        {
            if (shut == value) return;
            shut = value;
            Revision++;
        }
    }

    public void AddTo(GridCells cells)
    {
        if (!shut) return;
        (long x, long z) first = cells.ColumnAt(YardMap.GateMin), last = cells.ColumnAt(YardMap.GateMax);
        for (long z = first.z; z <= last.z; z++)
            for (long x = first.x; x <= last.x; x++)
                foreach (GridSupport support in cells.Column(x, z))
                    if (support.StandingY >= YardMap.GateMin.Y - .1f && support.StandingY < YardMap.GateMax.Y)
                        cells.Block(support.Cell);
    }
}
