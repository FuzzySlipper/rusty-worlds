using System.Numerics;

namespace RustyWorlds.Towns.Blocks;

/// <summary>Finds the line of a wall that goes round some cells at a distance.</summary>
internal static class WallLine
{
    /// <summary>
    /// The points of each wall: the one that goes round everything first, and then those round yards that no block fills. They are east and south in metres, with the cell that each stands beside. Where the wall goes from a
    /// higher cell to a lower one there are two points in the same place.
    /// </summary>
    /// <param name="cells">The cells within.</param>
    /// <param name="side">How long a cell's side is.</param>
    /// <param name="beyond">How far from the cells the wall stands.</param>
    internal static IEnumerable<IReadOnlyList<(CellGround Of, Vector2 At)>> Round(IEnumerable<CellGround> cells, float side, float beyond)
    {
        Dictionary<Cell, CellGround> within = cells.ToDictionary(one => one.Cell);
        // Each side past which nothing lies, by the corner where it begins. The cell is to its right as one goes along.
        List<(Cell From, Cell To, BlockSide Side, CellGround Of)> edges = [];
        foreach (CellGround one in within.Values.OrderBy(one => one.Cell.Row).ThenBy(one => one.Cell.Column))
            foreach (BlockSide edge in Enum.GetValues<BlockSide>())
                if (!within.ContainsKey(one.Cell.Beside(edge))) edges.Add((Corner(one.Cell, (int)edge), Corner(one.Cell, (int)edge + 1), edge, one));
        while (edges.Count > 0)
        {
            List<(BlockSide Side, CellGround Of, Cell From)> loop = [];
            (Cell From, Cell To, BlockSide Side, CellGround Of) next = edges[0];
            Cell start = next.From;
            while (true)
            {
                edges.Remove(next);
                loop.Add((next.Side, next.Of, next.From));
                if (next.To == start) break;
                (Cell at, BlockSide going) = (next.To, next.Side);
                // Where two cells touch at a corner only, it stays with its own.
                next = edges.Where(edge => edge.From == at).OrderBy(edge => ((int)edge.Side - (int)going + 5) % 4 == 2 ? 0 : 1).First();
            }
            List<(CellGround, Vector2)> line = [];
            for (int i = 0; i < loop.Count; i++)
            {
                (BlockSide before, CellGround was, _) = loop[(i + loop.Count - 1) % loop.Count];
                (BlockSide now, CellGround of, Cell from) = loop[i];
                Vector2 at = new Vector2(from.Column, from.Row) * side + (before == now ? Out(now) : Out(before) + Out(now)) * beyond;
                if (before == now && was.Height == of.Height) continue;
                if (was.Height != of.Height) line.Add((was, at));
                line.Add((of, at));
            }
            line.Add(line[0]);
            yield return line;
        }
    }

    /// <summary>A corner of a cell, clockwise from the north-west.</summary>
    private static Cell Corner(Cell of, int corner) => (corner % 4) switch { 0 => of, 1 => new(of.Column + 1, of.Row), 2 => new(of.Column + 1, of.Row + 1), _ => new(of.Column, of.Row + 1) };

    private static Vector2 Out(BlockSide side) => side switch { BlockSide.North => new(0, -1), BlockSide.East => new(1, 0), BlockSide.South => new(0, 1), _ => new(-1, 0) };
}
