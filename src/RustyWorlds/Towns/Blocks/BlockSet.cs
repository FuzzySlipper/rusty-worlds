using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns.Blocks;

/// <summary>A block as it lies one way.</summary>
public sealed class TurnedBlock
{
    private readonly string[] sides = new string[4];
    private readonly int[] counts;
    private readonly BlockSet set;

    internal TurnedBlock(BlockSet set, Block block, Turning turning, int index)
    {
        (this.set, Block, Turning, Index) = (set, block, turning, index);
        float side = set.Side;
        foreach (BlockSide from in Enum.GetValues<BlockSide>()) sides[(int)turning.Of(from)] = block.At(from);
        Plots = [.. block.Plots.Select(plot => plot with { At = turning.Of(plot.At, side), Yaw = turning.Of(plot.Yaw) })];
        Streets = [.. block.Streets.Select(street => street with { Line = [.. street.Line.Select(point => turning.Of(point, side))] })];
        Spots = [.. block.Spots.Select(spot =>
        {
            return spot with { At = Turned(spot.At), Yaw = turning.Of(spot.Yaw), Rest = spot.Rest is Rest rest ? rest with { At = Turned(rest.At), Yaw = turning.Of(rest.Yaw) } : null };

            Vector3 Turned(Vector3 drawn)
            {
                Vector2 at = turning.Of(new Vector2(drawn.X, drawn.Z), side);
                return new(at.X, drawn.Y, at.Y);
            }
        })];
        counts = new int[set.Words.Count];
        foreach (string word in block.Words.Concat(block.Plots.SelectMany(plot => plot.Words))) counts[set.Words[word]]++;
        for (int i = 0; i < 4; i++)
        {
            Kinds[i] = set.Kinds[sides[i]];
            IsStreet[i] = set.IsStreet(sides[i]);
        }
        Join();
    }

    public Block Block { get; }
    public Turning Turning { get; }

    /// <summary>The plots, streets and spots as they lie now, from the north-west corner of the block as it lies.</summary>
    public IReadOnlyList<Plot> Plots { get; }
    public IReadOnlyList<BlockStreet> Streets { get; }
    public IReadOnlyList<LocalSpot> Spots { get; }

    /// <summary>What the side is that looks this way now.</summary>
    public string this[BlockSide side] => sides[(int)side];

    /// <summary>How many of the block's words and its plots' words are this one.</summary>
    public int Count(string word) => set.Words.TryGetValue(word, out int index) ? counts[index] : 0;

    /// <summary>What the ground is laid with at a point of the block as it lies, or null outside it or where the game hasn't said.</summary>
    public char? GroundAt(Vector2 at)
    {
        if (Block.Ground.Count == 0 || at.X < 0 || at.Y < 0 || at.X >= set.Side || at.Y >= set.Side) return null;
        // The way back: first unturned, and then unmirrored.
        at = new Turning(-Turning.Quarters).Of(at, set.Side);
        if (Turning.Mirrored) at.Y = set.Side - at.Y;
        int many = Block.Ground.Count;
        return Block.Ground[Math.Clamp((int)(at.Y / set.Side * many), 0, many - 1)][Math.Clamp((int)(at.X / set.Side * many), 0, many - 1)];
    }

    public override string ToString() => Turning == default ? Block.Name : $"{Block.Name} {Turning}";

    internal int Index { get; }
    internal int[] Kinds { get; } = new int[4];
    internal bool[] IsStreet { get; } = new bool[4];
    internal ReadOnlySpan<int> Counts => counts;
    internal bool HasStreet => IsStreet[0] || IsStreet[1] || IsStreet[2] || IsStreet[3];

    /// <summary>Whether people want to go there, and it has no street of its own.</summary>
    internal bool IsCutOffAlone => !HasStreet && (Plots.Count > 0 || Spots.Count > 0);

    /// <summary>Which sides one gets to from which within the block: those with the same number. -1 is no street.</summary>
    internal int[] Joined { get; } = [-1, -1, -1, -1];

    /// <summary>How wide the street is that leaves on each side, and how far it goes straight from there.</summary>
    internal float[] Widths { get; } = new float[4];
    internal float[] Straight { get; } = new float[4];

    internal static Vector2 MiddleOf(BlockSide side, float length) => side switch
    {
        BlockSide.North => new(length / 2, 0),
        BlockSide.East => new(length, length / 2),
        BlockSide.South => new(length / 2, length),
        _ => new(0, length / 2),
    };

    /// <summary>
    /// A street of the block as a line east, up and south from its north-west corner, which goes up at the sides beyond which the next block lies higher.
    /// </summary>
    /// <param name="street">One of <see cref="Streets"/>.</param>
    /// <param name="rises">How much higher the ground lies beyond each side, or nothing where the street stays level.</param>
    /// <param name="slope">How far it goes for each metre.</param>
    /// <param name="side">How long a block's side is.</param>
    internal static List<Vector3> Climbing(BlockStreet street, ReadOnlySpan<float> rises, float slope, float side)
    {
        List<Vector3> line = [.. street.Line.Select(point => new Vector3(point.X, 0, point.Y))];
        for (int i = 0; i < rises.Length; i++)
        {
            if (rises[i] <= 0) continue;
            Vector2 edge = MiddleOf((BlockSide)i, side), foot = edge + Ahead((BlockSide)i) * (rises[i] * slope);
            Vector3 low = new(foot.X, 0, foot.Y), high = new(edge.X, rises[i], edge.Y);
            if (Vector2.Distance(street.Line[0], edge) < BlockSet.Close) Begin(line, low, high);
            if (Vector2.Distance(street.Line[^1], edge) >= BlockSet.Close) continue;
            line.Reverse();
            Begin(line, low, high);
            line.Reverse();
        }
        return line;

        // The steps may be longer than the first stretch, if the next one goes on straight ahead.
        static void Begin(List<Vector3> line, Vector3 low, Vector3 high)
        {
            line[0] = high;
            float run = Flat(low, high);
            while (line.Count > 1 && Flat(high, line[1]) < run + BlockSet.Close) line.RemoveAt(1);
            line.Insert(1, low);
        }
    }

    /// <summary>
    /// The same as <see cref="Joined"/> where streets climb, or null when the block is no good there: a street has no room to get up, or it goes up where another one meets it, and that one then leads nowhere.
    /// </summary>
    internal int[]? JoinedWith(ReadOnlySpan<float> rises, float slope)
    {
        Street[] lines = new Street[Streets.Count];
        for (int i = 0; i < lines.Length; i++)
        {
            List<Vector3> line = Climbing(Streets[i], rises, slope, set.Side);
            for (int k = 1; k < line.Count; k++)
                if (MathF.Abs(line[k].Y - line[k - 1].Y) * slope > Flat(line[k], line[k - 1]) + BlockSet.Close) return null;
            lines[i] = new(Streets[i].Name, line, Streets[i].Width);
        }
        // What lies higher than a step is beside the stairs and not on them.
        int[] group = Groups(lines, BlockTown.Step), joined = [-1, -1, -1, -1];
        for (int side = 0; side < 4; side++)
            for (int i = 0; i < lines.Length; i++)
                if (IsStreet[side] && (IsAt(Streets[i].Line[0], side) || IsAt(Streets[i].Line[^1], side))) joined[side] = group[i];
        // In a street that leads out nowhere any more nobody could be.
        foreach (int one in group)
            if (!joined.Contains(one)) return null;
        return joined;

        bool IsAt(Vector2 point, int side) => Vector2.Distance(point, MiddleOf((BlockSide)side, set.Side)) < BlockSet.Close;
    }

    private static float Flat(Vector3 one, Vector3 other) => Vector2.Distance(Local.Flat(one), Local.Flat(other));

    /// <summary>For each street a number, which is the same for those that meet.</summary>
    private static int[] Groups(Street[] lines, float? level = null)
    {
        int[] group = [.. Enumerable.Range(0, lines.Length)];
        Dictionary<string, int> named = [];
        for (int i = 0; i < lines.Length; i++) named.Add(lines[i].Name, i);
        foreach (StreetMeeting meeting in level is float most ? Meet.Find(lines, [], most) : Meet.Find(lines, []))
        {
            (int one, int other) = (group[named[meeting.Street]], group[named[meeting.With]]);
            for (int i = 0; i < group.Length; i++)
                if (group[i] == other) group[i] = one;
        }
        return group;
    }

    private void Join()
    {
        int[] group = Groups([.. Streets.Select(street => new Street(street.Name, [.. street.Line.Select(point => new Vector3(point.X, 0, point.Y))], street.Width))]);
        HashSet<int> leading = [];
        foreach (BlockSide side in Enum.GetValues<BlockSide>())
        {
            Vector2 middle = MiddleOf(side, set.Side);
            for (int i = 0; i < Streets.Count; i++)
            {
                IReadOnlyList<Vector2> line = Streets[i].Line;
                bool first = Vector2.Distance(line[0], middle) < BlockSet.Close;
                if (!first && Vector2.Distance(line[^1], middle) >= BlockSet.Close) continue;
                if (!IsStreet[(int)side]) throw set.Wrong(Block, $"its street '{Streets[i].Name}' leaves where the side is '{this[side]}', which is no street");
                (Joined[(int)side], Widths[(int)side]) = (group[i], MathF.Max(Widths[(int)side], Streets[i].Width));
                Straight[(int)side] = MathF.Max(Straight[(int)side], StraightFrom(first ? line : [.. line.Reverse()], side));
                leading.Add(group[i]);
            }
            if (IsStreet[(int)side] && Joined[(int)side] < 0) throw set.Wrong(Block, $"a side is '{this[side]}', and no street ends in the middle of it");
        }
        if (group.FirstOrDefault(one => !leading.Contains(one), -1) is >= 0 and int lost) throw set.Wrong(Block, $"nobody gets to its street '{Streets[lost].Name}' from any side");
    }

    /// <summary>Which way one goes who comes in at a side.</summary>
    private static Vector2 Ahead(BlockSide side) => side switch { BlockSide.North => new(0, 1), BlockSide.East => new(-1, 0), BlockSide.South => new(0, -1), _ => new(1, 0) };

    /// <summary>How far a street that comes in at a side goes straight ahead.</summary>
    private static float StraightFrom(IReadOnlyList<Vector2> line, BlockSide side)
    {
        Vector2 ahead = Ahead(side);
        float far = 0;
        for (int i = 1; i < line.Count; i++)
        {
            Vector2 way = line[i] - line[i - 1];
            if (MathF.Abs(way.X * ahead.Y - way.Y * ahead.X) > BlockSet.Close || Vector2.Dot(way, ahead) < 0) break;
            far += Vector2.Dot(way, ahead);
        }
        return far;
    }
}

/// <summary>
/// The blocks that a game's towns are made of, and how large they are. It says at once what is wrong with a block. The same set serves for any number of towns, also on several threads.
/// </summary>
public sealed class BlockSet
{
    /// <summary>What lies nearer than this is in the same place, in metres.</summary>
    internal const float Close = .01f;

    private readonly HashSet<string> streets;
    private readonly bool[,] meets;
    private readonly Dictionary<(string, Turning), TurnedBlock> byName = [];

    /// <param name="side">How long a block's side is, in metres.</param>
    /// <param name="streets">Which kinds of side are a street. In the middle of such a side a street of the block ends.</param>
    /// <param name="blocks">The blocks. Their order counts for nothing.</param>
    /// <param name="meets">Whether two kinds of side may lie beside each other. Without it they have to be the same.</param>
    public BlockSet(float side, IEnumerable<string> streets, IEnumerable<Block> blocks, Func<string, string, bool>? meets = null)
    {
        if (!(float.IsFinite(side) && side > 0)) throw new ArgumentOutOfRangeException(nameof(side), side, "How long is a block's side?");
        (Side, this.streets) = (side, new(streets, StringComparer.Ordinal));
        Block[] all = [.. blocks.OrderBy(block => block.Name, StringComparer.Ordinal)];
        foreach (string word in all.SelectMany(block => block.Words.Concat(block.Plots.SelectMany(plot => plot.Words)))) Words.TryAdd(word, Words.Count);
        foreach (string kind in all.SelectMany(block => new[] { block.North, block.East, block.South, block.West })) Kinds.TryAdd(kind, Kinds.Count);
        List<TurnedBlock> turned = [];
        for (int i = 0; i < all.Length; i++)
        {
            Block block = all[i];
            if (i > 0 && all[i - 1].Name == block.Name) throw Wrong(block, "there are two of that name");
            Look(block);
            foreach (Turning turning in block.Turnings.Distinct())
            {
                TurnedBlock one = new(this, block, turning, turned.Count);
                turned.Add(one);
                byName.Add((block.Name, turning), one);
            }
        }
        Turned = [.. turned];
        this.meets = new bool[Kinds.Count, Kinds.Count];
        foreach ((string one, int i) in Kinds)
            foreach ((string other, int j) in Kinds) this.meets[i, j] = meets is null ? i == j : meets(one, other) || meets(other, one);
    }

    /// <summary>How long a block's side is, in metres.</summary>
    public float Side { get; }

    /// <summary>Every block in every way in which it may lie.</summary>
    public IReadOnlyList<TurnedBlock> Turned { get; }

    /// <summary>A block as it lies one way.</summary>
    public TurnedBlock this[string name, Turning turning = default] => Find(name, turning) ?? throw new KeyNotFoundException($"There is no block '{name}' that may lie {turning}.");

    /// <summary>The same, or null when there is none.</summary>
    public TurnedBlock? Find(string name, Turning turning = default) => byName.GetValueOrDefault((name, turning));

    /// <summary>Whether this kind of side is a street.</summary>
    public bool IsStreet(string kind) => streets.Contains(kind);

    internal Dictionary<string, int> Words { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, int> Kinds { get; } = new(StringComparer.Ordinal);
    internal bool Meets(int kind, int other) => meets[kind, other];

    internal ArgumentException Wrong(Block block, string says) => new($"The block '{block.Name}' can't be laid: {says}.", "blocks");

    private void Look(Block block)
    {
        if (block.Turnings.Count == 0) throw Wrong(block, "it says no way in which it may lie");
        Once(block.Plots.Select(plot => plot.Name), "plots");
        Once(block.Streets.Select(street => street.Name), "streets");
        Once(block.Spots.Select(spot => spot.Name), "spots");
        if (block.Ground.Any(row => row.Length != block.Ground.Count)) throw Wrong(block, $"its ground has {block.Ground.Count} rows, so each needs as many letters");
        foreach (BlockStreet street in block.Streets)
            if (street.Line.Count < 2 || !(street.Width > 0) || street.Line.Any(point => !IsIn(point))) throw Wrong(block, $"its street '{street.Name}' has no width, no length, or leaves the block");
        foreach (Plot plot in block.Plots)
        {
            if (!(plot.Size.X > 0 && plot.Size.Y > 0) || plot.Corners().Any(corner => !IsIn(corner, plot.Beyond))) throw Wrong(block, $"its plot '{plot.Name}' has no size, or leaves the block");
            foreach (Plot other in block.Plots.TakeWhile(other => other != plot))
                if (Overlap(plot.Corners(-Close), other.Corners(-Close))) throw Wrong(block, $"its plots '{other.Name}' and '{plot.Name}' lie on each other");
        }

        void Once(IEnumerable<string> names, string what)
        {
            if (names.GroupBy(name => name).FirstOrDefault(same => same.Count() > 1) is { Key: string twice }) throw Wrong(block, $"two of its {what} are called '{twice}'");
        }
    }

    private bool IsIn(Vector2 point, float beyond = 0) =>
        point.X >= -Close - beyond && point.Y >= -Close - beyond && point.X <= Side + Close + beyond && point.Y <= Side + Close + beyond;

    /// <summary>Whether two shapes without dents share any ground: no line parts them.</summary>
    internal static bool Overlap(ReadOnlySpan<Vector2> one, ReadOnlySpan<Vector2> other) => !Parts(one, other) && !Parts(other, one);

    private static bool Parts(ReadOnlySpan<Vector2> one, ReadOnlySpan<Vector2> other)
    {
        for (int i = 0; i < one.Length; i++)
        {
            Vector2 edge = one[(i + 1) % one.Length] - one[i], across = new(-edge.Y, edge.X);
            (float least, float most, float from, float to) = (float.MaxValue, float.MinValue, float.MaxValue, float.MinValue);
            foreach (Vector2 point in one) (least, most) = (MathF.Min(least, Vector2.Dot(point, across)), MathF.Max(most, Vector2.Dot(point, across)));
            foreach (Vector2 point in other) (from, to) = (MathF.Min(from, Vector2.Dot(point, across)), MathF.Max(to, Vector2.Dot(point, across)));
            if (most <= from || to <= least) return true;
        }
        return false;
    }
}
