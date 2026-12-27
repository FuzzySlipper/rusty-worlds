namespace RustyWorlds.Land;

/// <summary>Works out how high a road runs: one number for each metre or so of its line.</summary>
internal static class RoadPlan
{
    // The line is looked at every so many metres, and has a point at least every so many in the end.
    private const double Look = 1, Points = 3;
    // Two waters with less dry road between them than this have one bridge.
    private const double Islet = 4;
    // A road stays so far above water that it runs beside.
    private const double AboveWater = 0.2;
    // A beach is part of a crossing up to where a road can lie on it in full, but no further than this from the water. A road can run along a shore for a long way.
    private const double Beach = 10;

    /// <summary>What there is on the line at one point.</summary>
    /// <param name="Land">The ground before any road, and with the places if it lies in one.</param>
    /// <param name="Level">How high the water stands whose bed or shore it is, or that it runs beside.</param>
    /// <param name="Surface">How high the water stands that covers it, or negative infinity.</param>
    /// <param name="Bed">Whether it is under water or in a river's dry bed, where no road can lie on the ground.</param>
    /// <param name="Firm">Whether the ground there can be made as high as the road in full. On a low beach it can't.</param>
    /// <param name="Held">How high it has to be there, because there is a place or a road already.</param>
    /// <param name="OnPlace">Whether it is on a place itself, whose ground a road doesn't shape.</param>
    internal readonly record struct OnLine(double Land, double Level, double Surface, WaterKind Water, bool Bed, bool Firm, double? Held, bool OnPlace)
    {
        internal static OnLine Known(double height, bool onPlace) => new(height, double.NegativeInfinity, double.NegativeInfinity, WaterKind.None, false, true, height, onPlace);
    }

    internal static LevelRoad Make(string name, IReadOnlyList<(double X, double Z)> line, RoadRules rules, Func<double, double, OnLine> look)
    {
        // Its points: those of the line, and others between them.
        List<(double X, double Z, double Along, bool Corner)> at = [];
        foreach ((double x, double z) in line)
        {
            if (!double.IsFinite(x) || !double.IsFinite(z)) throw new ArgumentException($"'{name}' has a point at {x}, {z}.", nameof(line));
            if (at.Count == 0) { at.Add((x, z, 0, true)); continue; }
            (double fromX, double fromZ, double from, _) = at[^1];
            double length = Math.Sqrt((x - fromX) * (x - fromX) + (z - fromZ) * (z - fromZ));
            if (length < 1e-6) continue;
            int parts = (int)Math.Ceiling(length / Look);
            for (int k = 1; k < parts; k++) at.Add((fromX + (x - fromX) * k / parts, fromZ + (z - fromZ) * k / parts, from + length * k / parts, false));
            at.Add((x, z, from + length, true));
        }
        int count = at.Count;
        if (count < 2) throw new ArgumentException($"'{name}' leads nowhere. A road needs two points that lie apart.", nameof(line));

        OnLine[] seen = new OnLine[count];
        for (int i = 0; i < count; i++) seen[i] = look(at[i].X, at[i].Z);
        List<Span> waters = Waters(at, seen, rules);

        // How far the road may rise from each point to the next. A deck is level.
        double[] rise = new double[count - 1];
        int[] over = new int[count];
        Array.Fill(over, -1);
        for (int w = 0; w < waters.Count; w++)
            for (int i = waters[w].First; i <= waters[w].Last; i++) over[i] = w;
        double Flat(int i) => at[i + 1].Along - at[i].Along;
        for (int i = 0; i + 1 < count; i++) rise[i] = over[i] >= 0 && over[i] == over[i + 1] ? 0 : rules.Steepest * Flat(i);
        SteepenBetweenHeld(at, seen, rise);
        foreach (Span water in waters)
        {
            // A deck that can't be as high as it should is still above the water, if the road has to be steeper for that.
            int before = water.First, after = water.Last;
            while (before >= 0 && seen[before].Held is null) before--;
            while (after < count && seen[after].Held is null) after++;
            if (before >= 0 && before < water.First) Steepen(at, rise, before, water.First, water.Surface + AboveWater - seen[before].Held!.Value);
            if (after < count && after > water.Last) Steepen(at, rise, water.Last, after, water.Surface + AboveWater - seen[after].Held!.Value);
        }

        // As high as it can be from where it is held, as high as it has to be over water, and what it would be by itself.
        double[] highest = new double[count], lowest = new double[count], wanted = Wanted(at, seen, waters, over, rules);
        for (int i = 0; i < count; i++) highest[i] = seen[i].Held ?? double.PositiveInfinity;
        Spread(highest, rise, most: true);
        for (int i = 0; i < count; i++)
            lowest[i] = seen[i].Held ?? Math.Min(highest[i], over[i] >= 0 ? waters[over[i]].Surface + (waters[over[i]].Ford ? AboveWater : rules.Clearance) : seen[i].Level + AboveWater);
        Spread(lowest, rise, most: false);

        // The lowest line that is nowhere too steep and nowhere below what is wanted, and the highest that is nowhere above it. Halfway between
        // the two is not too steep either, and no other line has a smaller greatest distance from what is wanted.
        double[] above = [.. wanted], below = [.. wanted], height = new double[count];
        Spread(above, rise, most: false);
        Spread(below, rise, most: true);
        // Between two places so far apart in height that there is only one line the two bounds are the same, but for the last digits of a number.
        for (int i = 0; i < count; i++) height[i] = Math.Clamp((above[i] + below[i]) / 2, Math.Min(lowest[i], highest[i]), highest[i]);

        double steepest = 0, filled = 0, cut = 0;
        for (int i = 0; i < count; i++)
        {
            if (i > 0 && !(seen[i].OnPlace && seen[i - 1].OnPlace) && !(over[i] >= 0 && over[i] == over[i - 1] && waters[over[i]].Ford)) steepest = Math.Max(steepest, Math.Abs(height[i] - height[i - 1]) / Flat(i - 1));
            if (over[i] >= 0 || seen[i].Held is not null) continue;
            filled = Math.Max(filled, height[i] - seen[i].Land);
            cut = Math.Max(cut, seen[i].Land - height[i]);
        }

        RoadPoint Point(int i) => new(at[i].X, height[i], at[i].Z, at[i].Along);
        RoadCrossing[] crossings = [.. waters.Select(w => new RoadCrossing(Point(w.First), Point(w.Last), w.Ford, w.Kind, w.Surface, w.Deepest))];
        foreach (Span water in waters.Where(w => w.Ford))
            for (int i = water.First + 1; i < water.Last; i++) height[i] = seen[i].Land;

        List<RoadPoint> points = [Point(0)];
        for (int i = 1; i < count; i++)
        {
            bool end = over[i] != over[i - 1] || (i + 1 < count && over[i] != over[i + 1]);
            bool edge = i + 1 < count && (seen[i].Held is null) != (seen[i + 1].Held is null) || (seen[i].Held is null) != (seen[i - 1].Held is null);
            // A ford can be so narrow that the next point would be on its other bank.
            bool ford = over[i] >= 0 && waters[over[i]].Ford;
            if (at[i].Corner || end || edge || ford || i == count - 1 || at[i].Along - points[^1].Along >= Points - Look / 2) points.Add(Point(i));
        }
        return new(name, rules, [.. points], crossings, steepest, filled, cut);
    }

    /// <summary>A stretch of water with its two banks.</summary>
    private readonly record struct Span(int First, int Last, bool Ford, WaterKind Kind, double Surface, double Deepest);

    private static List<Span> Waters(List<(double X, double Z, double Along, bool Corner)> at, OnLine[] seen, RoadRules rules)
    {
        List<(int First, int Last)> wet = [];
        for (int i = 0; i < seen.Length; i++)
        {
            if (!seen[i].Bed || seen[i].Held is not null) continue;
            if (wet.Count > 0 && wet[^1].Last >= i) continue;
            (int from, int to) = (i, i);
            while (to + 1 < seen.Length && seen[to + 1] is { Bed: true, Held: null }) to++;
            (int first, int last) = (from, to);
            while (first > 0 && seen[first - 1] is { Firm: false, Held: null } && at[from].Along - at[first - 1].Along <= Beach) first--;
            while (last + 1 < seen.Length && seen[last + 1] is { Firm: false, Held: null } && at[last + 1].Along - at[to].Along <= Beach) last++;
            if (wet.Count > 0 && at[first].Along - at[wet[^1].Last].Along <= Islet + 2 * rules.Landing && !Enumerable.Range(wet[^1].Last, Math.Max(0, first - wet[^1].Last)).Any(k => seen[k].Held is not null))
                wet[^1] = (Math.Min(first, wet[^1].First), Math.Max(last, wet[^1].Last));
            else wet.Add((first, last));
            i = to;
        }
        List<Span> waters = [];
        foreach ((int from, int to) in wet)
        {
            (int first, int last) = (from, to);
            // To the bank, and on to where the crossing begins. A place that stands at the water is a bank too.
            while (first > 0 && (first == from || at[from].Along - at[first].Along < rules.Landing) && !(first != from && seen[first].Held is not null)) first--;
            while (last + 1 < seen.Length && (last == to || at[last].Along - at[to].Along < rules.Landing) && !(last != to && seen[last].Held is not null)) last++;
            double surface = double.NegativeInfinity, deepest = 0;
            WaterKind kind = WaterKind.None;
            for (int i = from; i <= to; i++)
            {
                if (seen[i].Water == WaterKind.None) continue;
                surface = Math.Max(surface, seen[i].Surface);
                if (seen[i].Surface - seen[i].Land >= deepest) (deepest, kind) = (seen[i].Surface - seen[i].Land, seen[i].Water);
            }
            waters.Add(new(first, last, deepest <= rules.FordTo, kind, surface, deepest));
        }
        return waters;
    }

    /// <summary>Two places that lie too high above each other for the way between them have a steeper road, and evenly so.</summary>
    private static void SteepenBetweenHeld(List<(double X, double Z, double Along, bool Corner)> at, OnLine[] seen, double[] rise)
    {
        for (int i = 0, last = -1; i < seen.Length; i++)
        {
            if (seen[i].Held is not double height) continue;
            if (last >= 0) Steepen(at, rise, last, i, Math.Abs(height - seen[last].Held!.Value));
            last = i;
        }
    }

    /// <summary>Has the road rise so far between two of its points, if it couldn't.</summary>
    private static void Steepen(List<(double X, double Z, double Along, bool Corner)> at, double[] rise, int from, int to, double needs)
    {
        double may = 0;
        for (int k = from; k < to; k++) may += rise[k];
        if (needs <= may) return;
        for (int k = from; k < to; k++) rise[k] = may > 0 ? rise[k] * needs / may : needs * (at[k + 1].Along - at[k].Along) / (at[to].Along - at[from].Along);
    }

    /// <summary>The land with its short bumps evened out, and over each water one height for all of it.</summary>
    private static double[] Wanted(List<(double X, double Z, double Along, bool Corner)> at, OnLine[] seen, List<Span> waters, int[] over, RoadRules rules)
    {
        double[] wanted = new double[seen.Length];
        double reach = rules.Evens / 2;
        for (int i = 0, from = 0; i < seen.Length; i++)
        {
            if (seen[i].Held is double held) { wanted[i] = held; continue; }
            while (at[i].Along - at[from].Along >= reach && from < i) from++;
            double sum = 0, weights = 0;
            for (int k = from; k < seen.Length && at[k].Along - at[i].Along < reach; k++)
            {
                if (over[k] >= 0 && k != i) continue;
                double w = reach > 0 ? 1 - Math.Abs(at[k].Along - at[i].Along) / reach : 1;
                if (w <= 0) continue;
                (sum, weights) = (sum + w * seen[k].Land, weights + w);
            }
            wanted[i] = weights > 0 ? sum / weights : seen[i].Land;
        }
        foreach (Span water in waters)
        {
            double height = water.Ford ? Math.Min(seen[water.First].Land, seen[water.Last].Land) : water.Surface + rules.Clearance;
            for (int i = water.First; i <= water.Last; i++)
                if (seen[i].Held is null) wanted[i] = height;
        }
        return wanted;
    }

    /// <summary>Lowers each height, or raises it, until none is further from its neighbours' than it may be.</summary>
    private static void Spread(double[] height, double[] rise, bool most)
    {
        for (int i = 1; i < height.Length; i++) height[i] = most ? Math.Min(height[i], height[i - 1] + rise[i - 1]) : Math.Max(height[i], height[i - 1] - rise[i - 1]);
        for (int i = height.Length - 2; i >= 0; i--) height[i] = most ? Math.Min(height[i], height[i + 1] + rise[i]) : Math.Max(height[i], height[i + 1] - rise[i]);
    }
}
