using System.Collections;

namespace RustyWorlds.Land;

/// <summary>The largest craft a river carries: none, a canoe, a laden boat, or all the traffic of a great river.</summary>
public enum Navigability { None, Canoe, Boat, Great }

/// <summary>What a river's bed looks like: cut into rock, parted into many arms, winding, or wide open to the sea.</summary>
public enum ChannelType { Incised, Braided, Meandering, Estuary }

/// <summary>A stretch of river from a spring or a confluence to the next one, to a lake or to the sea. What it says of the water is true at its end.</summary>
/// <param name="Id">Its number in the network (<see cref="RiverNetwork.Paths"/>).</param>
/// <param name="Nodes">The network's nodes from its top down.</param>
/// <param name="Downstream">The reach it runs on into, or -1.</param>
/// <param name="Mouth">Whether it runs into the sea, or into a lagoon that does.</param>
/// <param name="Length">In metres.</param>
/// <param name="Catchment">The square kilometres it drains, wetter ones counting for more.</param>
/// <param name="Flow">Its mean flow, in cubic metres a second.</param>
/// <param name="Gradient">How steep its water is, rise over run.</param>
/// <param name="Width">In metres, from side to side.</param>
/// <param name="FullFlow">What it carries when it is full to its banks.</param>
/// <param name="BankHeight">How far the water rises until then, in metres.</param>
/// <param name="Velocity">How fast it runs by its gradient, in metres a second. A swimmer feels the <see cref="Current"/>.</param>
/// <param name="SeaNode">Where a mouth's water meets the sea, or -1. That is beyond the last of its nodes where a lagoon lies between.</param>
public sealed record Reach(int Id, int[] Nodes, int Downstream, bool Mouth, double Length, double Catchment, double Flow, double Gradient, double Width, double Depth,
    Navigability Class, double FullFlow, double BankHeight, double Velocity, ChannelType Channel, int SeaNode = -1)
{
    public int Source => Nodes[0];
    public int Outlet => Nodes[^1];
    /// <summary>The last node on land. At a mouth that is the one before the sea.</summary>
    public int Shore => Mouth && Nodes.Length > 1 ? Nodes[^2] : Outlet;

    /// <summary>
    /// How fast the water goes for a swimmer or a boat, in metres a second. It is never faster than the river's flow can fill its bed, or a
    /// trickle in a bed that is kept deep would run like a torrent.
    /// </summary>
    public double Current => Width * Depth > 0 ? Math.Min(Velocity, Flow / (Width * Depth)) : Velocity;
}

/// <summary>Where reaches meet: the node, those that run in, and the one that runs on.</summary>
public sealed record Confluence(int Node, int[] Inflows, int Outflow);

/// <summary>A lake between the reaches of a network.</summary>
/// <param name="Nodes">The network's nodes in its basin.</param>
/// <param name="Inflows">The reaches that run in.</param>
/// <param name="Outflow">The reach that runs on from it, or -1. If there are several it is the largest.</param>
/// <param name="Within">The reaches that lie in it from end to end.</param>
public sealed record LakeOnTheWay(Lake Lake, int[] Nodes, int[] Inflows, int Outflow, int[] Within);

/// <summary>
/// What the rivers of a large map are to those who live by them: how much water each reach carries, what can go on it, where reaches meet,
/// where they come to the sea or through a lake, how far a boat gets from there, and what ground they flood. It is worked out once from
/// a <see cref="RiverNetwork"/>, and always the same.
/// </summary>
public sealed class Waterways
{
    private readonly RiverNetwork rivers;
    private readonly BitArray plain;
    private readonly bool[] boats, canoes;

    /// <param name="flow">Where the water of each node goes, as <see cref="RiverNetwork.Make"/> gave it. It isn't kept.</param>
    /// <param name="moisture">How damp the country is at a place, 0 to 1, if a game has changed that from what the map says. Rivers swell more in dry country.</param>
    public Waterways(RiverNetwork rivers, Flow flow, WaterwaySettings settings, Func<double, double, double>? moisture = null)
    {
        (this.rivers, Settings) = (rivers, settings);
        moisture ??= (x, z) => rivers.Map.Smooth(x, z).Moisture;
        Reach[] reaches = [.. rivers.Paths.Select((nodes, r) => Measure(rivers, flow, settings, moisture, r, nodes))];
        Reaches = reaches;
        Dictionary<int, int> from = [];
        foreach (Reach reach in reaches) from[reach.Source] = reach.Id;
        Confluences = [.. reaches.Where(reach => reach.Downstream >= 0).GroupBy(reach => reach.Outlet).Where(meet => meet.Count() > 1).OrderBy(meet => meet.Key)
            .Select(meet => new Confluence(meet.Key, [.. meet.Select(reach => reach.Id)], from[meet.Key]))];
        (boats, canoes) = (FromSea(reaches, Navigability.Boat), FromSea(reaches, Navigability.Canoe));
        (BoatHeads, CanoeHeads) = (Heads(reaches, boats), Heads(reaches, canoes));
        Lakes = FindLakes();
        plain = Flooded();
    }

    public RiverNetwork Rivers => rivers;
    public WaterwaySettings Settings { get; }
    public LandGrid Grid => rivers.Grid;

    /// <summary>Every reach, by its number.</summary>
    public IReadOnlyList<Reach> Reaches { get; }
    public IEnumerable<Reach> Mouths => Reaches.Where(reach => reach.Mouth);
    /// <summary>Where reaches meet, node by node.</summary>
    public IReadOnlyList<Confluence> Confluences { get; }
    /// <summary>The map's lakes, by their numbers there.</summary>
    public IReadOnlyList<LakeOnTheWay> Lakes { get; }

    /// <summary>The reaches in which a boat, or a canoe, that came up from the sea can go no further.</summary>
    public IReadOnlyList<int> BoatHeads { get; }
    public IReadOnlyList<int> CanoeHeads { get; }
    /// <summary>Whether a boat, or a canoe, can come up from the sea all the way to a reach.</summary>
    public bool BoatFromSea(int reach) => boats[reach];
    public bool CanoeFromSea(int reach) => canoes[reach];

    /// <summary>Whether a node is ground that a river covers when it is full and a storm comes.</summary>
    public bool OnFloodPlain(int node) => plain[node];

    /// <summary>How many nodes a reach's flood plain goes out from the river, or 0 where a canoe can't float.</summary>
    public int FloodPlainNodes(Reach reach) =>
        reach.Flow < Settings.CanoeFlow ? 0 : Math.Max(1, (int)Math.Ceiling(Math.Max(Grid.Spacing, Settings.FloodPlainWidths * reach.Width) / Grid.Spacing));

    /// <summary>The mouth by which the water of a reach comes to the sea, or -1 when it doesn't.</summary>
    public int MouthOf(int reach)
    {
        while (reach >= 0 && !Reaches[reach].Mouth) reach = Reaches[reach].Downstream;
        return reach;
    }

    /// <summary>Whether a reach runs gently enough at one of its nodes to go through it on foot. At its two ends that is never said.</summary>
    /// <param name="k">Which of its nodes, by their order.</param>
    public bool CanFord(Reach reach, int k) => k >= 1 && k + 1 < reach.Nodes.Length
        && (rivers.Elevation[reach.Nodes[k - 1]] - rivers.Elevation[reach.Nodes[k + 1]]) / (2 * Grid.Spacing) <= Settings.FordGradient;

    /// <summary>Nodes of a reach where it can be waded, looking at one in so many, and at all of them for 1 or less.</summary>
    public IEnumerable<int> Fords(Reach reach, int every)
    {
        every = Math.Max(1, every);
        for (int k = every / 2; k + 1 < reach.Nodes.Length; k += every)
            if (CanFord(reach, k)) yield return reach.Nodes[k];
    }

    /// <summary>Whether a stream that nobody can travel on joins a river there that a canoe can use.</summary>
    public bool StreamJoins(Confluence confluence) =>
        Reaches[confluence.Outflow].Class >= Navigability.Canoe && confluence.Inflows.Any(reach => Reaches[reach].Class == Navigability.None);

    /// <summary>The first node of a lake's outflow below the lake, or -1 if it has none.</summary>
    public int Below(LakeOnTheWay lake)
    {
        if (lake.Outflow < 0) return -1;
        int[] course = Reaches[lake.Outflow].Nodes;
        int last = Array.FindLastIndex(course, new HashSet<int>(lake.Nodes).Contains);
        return last >= 0 && last + 1 < course.Length ? course[last + 1] : -1;
    }

    private static Reach Measure(RiverNetwork rivers, Flow flow, WaterwaySettings s, Func<double, double, double> moisture, int r, int[] nodes)
    {
        (LandGrid grid, LandMap map, float[] elevation, WaterSettings water) = (rivers.Grid, rivers.Map, rivers.Elevation, rivers.Map.Water);
        double sea = map.Heights.WaterLevel;
        int outlet = nodes[^1], end = outlet;
        // Below its end the water may cross a lagoon before it comes to the sea.
        while (elevation[end] < sea && !IsSea(end) && flow.Receiver[end] != Flow.Leaves) end = flow.Receiver[end];
        bool mouth = elevation[outlet] < sea && IsSea(end);

        double length = 0, catchment = 0;
        for (int k = 0; k < nodes.Length - 1; k++)
        {
            length += flow.Distance[nodes[k]] * grid.Spacing;
            catchment = Math.Max(catchment, Land.Rivers.Catchment(grid, rivers.Discharge[nodes[k]]));
        }
        double carries = water.FlowFrom(catchment), depth = water.Depth(carries), width = 2 * water.HalfWidth(carries);
        // In single precision, as the heights are.
        double drop = Math.Max(elevation[nodes[0]], (float)sea) - Math.Max(elevation[outlet], (float)sea);
        double gradient = length > 0 ? Math.Max(0, drop) / length : 0;
        int middle = nodes[nodes.Length / 2];
        double full = carries * (s.DampSwelling + s.DrySwelling * (1 - Math.Clamp(moisture(grid.X(middle), grid.Z(middle)), 0, 1)));
        Navigability largest = carries >= s.GreatFlow && gradient <= s.GreatGradient ? Navigability.Great
            : carries >= s.BoatFlow && gradient <= s.BoatGradient ? Navigability.Boat
            : carries >= s.CanoeFlow && gradient <= s.CanoeGradient ? Navigability.Canoe : Navigability.None;
        ChannelType channel = mouth && largest >= Navigability.Boat ? ChannelType.Estuary
            : gradient > s.IncisedGradient ? ChannelType.Incised
            : carries > 0 && gradient > s.BraidGradient * Math.Pow(carries, s.BraidExponent) ? ChannelType.Braided : ChannelType.Meandering;
        return new(r, nodes, mouth ? -1 : rivers.Downstream[r], mouth, length, catchment, carries, gradient, width, depth, largest,
            full, s.Stage(full, width, gradient) - s.Stage(carries, width, gradient), s.Velocity(depth, gradient), channel, mouth ? end : -1);

        // The sea of the map. Land that lies as low further in is a lagoon.
        bool IsSea(int node) => map.Smooth(grid.X(node), grid.Z(node)).Elevation < sea;
    }

    /// <summary>The reaches one can get to from the sea with a craft that all below them carry too.</summary>
    private static bool[] FromSea(Reach[] reaches, Navigability least)
    {
        bool[] known = new bool[reaches.Length], can = new bool[reaches.Length];
        List<int> way = [];
        foreach (Reach start in reaches)
        {
            way.Clear();
            int r = start.Id;
            while (r >= 0 && !known[r] && reaches[r].Class >= least && !reaches[r].Mouth)
            {
                way.Add(r);
                r = reaches[r].Downstream;
            }
            if (r >= 0 && !known[r]) (known[r], can[r]) = (true, reaches[r].Class >= least && reaches[r].Mouth);
            foreach (int above in way) (known[above], can[above]) = (true, r >= 0 && can[r]);
        }
        return can;
    }

    /// <summary>Those of them that no other runs into.</summary>
    private static int[] Heads(Reach[] reaches, bool[] can)
    {
        HashSet<int> goesOn = [.. reaches.Where(reach => can[reach.Id] && reach.Downstream >= 0).Select(reach => reach.Downstream)];
        return [.. reaches.Where(reach => can[reach.Id] && !goesOn.Contains(reach.Id)).Select(reach => reach.Id)];
    }

    /// <summary>A reach comes into a lake with a node outside and then one in it, and leaves it the other way about.</summary>
    private LakeOnTheWay[] FindLakes()
    {
        IReadOnlyList<Lake> lakes = rivers.Map.Lakes;
        if (lakes.Count == 0) return [];
        LandGrid grid = Grid, coarse = rivers.Map.Fields.Grid;
        Dictionary<int, int> of = [];
        foreach (Lake lake in lakes)
            foreach (int node in lake.Nodes) of[node] = lake.Id;
        int At(int node) => of.GetValueOrDefault(coarse.Nearest(grid.X(node), grid.Z(node)), -1);

        List<int>[] nodes = Lists(), inflows = Lists(), within = Lists();
        int[] outflow = [.. lakes.Select(_ => -1)];
        for (int i = 0; i < grid.Count; i++)
            if (At(i) is int lake and >= 0) nodes[lake].Add(i);
        foreach (Reach reach in Reaches)
        {
            int before = At(reach.Source);
            bool stays = before >= 0;
            foreach (int node in reach.Nodes.Skip(1))
            {
                int after = At(node);
                if (after == before) continue;
                stays = false;
                if (after >= 0 && !inflows[after].Contains(reach.Id)) inflows[after].Add(reach.Id);
                if (before >= 0 && !lakes[before].Closed && (outflow[before] < 0 || Reaches[outflow[before]].Flow < reach.Flow)) outflow[before] = reach.Id;
                before = after;
            }
            if (stays) within[before].Add(reach.Id);
        }
        return [.. lakes.Select(lake => new LakeOnTheWay(lake, [.. nodes[lake.Id]], [.. inflows[lake.Id]], outflow[lake.Id], [.. within[lake.Id]]))];

        List<int>[] Lists() => [.. lakes.Select(_ => new List<int>())];
    }

    private BitArray Flooded()
    {
        LandGrid grid = Grid;
        float[] elevation = rivers.Elevation;
        double sea = rivers.Map.Heights.WaterLevel;
        BitArray flooded = new(grid.Count);
        foreach (Reach reach in Reaches)
        {
            int far = FloodPlainNodes(reach);
            if (far == 0) continue;
            foreach (int node in reach.Nodes)
            {
                if (elevation[node] < sea) continue;
                double level = elevation[node] + reach.BankHeight + Settings.StormMargin;
                int cx = node % grid.Side, cz = node / grid.Side;
                for (int z = Math.Max(0, cz - far); z <= Math.Min(grid.Segments, cz + far); z++)
                    for (int x = Math.Max(0, cx - far); x <= Math.Min(grid.Segments, cx + far); x++)
                    {
                        int i = z * grid.Side + x;
                        if ((x - cx) * (x - cx) + (z - cz) * (z - cz) <= far * far && elevation[i] >= sea && elevation[i] <= level) flooded[i] = true;
                    }
            }
        }
        return flooded;
    }
}
