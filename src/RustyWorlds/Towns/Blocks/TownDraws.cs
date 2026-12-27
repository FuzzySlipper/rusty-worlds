namespace RustyWorlds.Towns.Blocks;

/// <summary>
/// The dice by which a town is made up, and the order in which its cells get their blocks. Both follow from its name, so it is the same town each time. A game that has made up towns before can bring its
/// own, and gets the towns that it had.
/// </summary>
/// <param name="town">The town's name.</param>
public class TownDraws(string town)
{
    private const ulong Start = 0xCBF29CE484222325, Step = 0x100000001B3;
    private readonly ulong name = Hash(town);

    /// <summary>In which order the cells get a block. From the side where one arrives it goes back, row by row.</summary>
    public virtual IEnumerable<Cell> Order(TownShape shape) =>
        shape.Cells.Select(one => one.Cell).OrderBy(shape.Behind).ThenBy(cell => shape.Arrival is BlockSide.North or BlockSide.South ? cell.Column : cell.Row);

    /// <summary>The block with the lowest number is tried first in a cell.</summary>
    public virtual ulong Of(Cell cell, TurnedBlock block) => Draw($"{cell}/{block.Block.Name}/{block.Turning.Quarters}{(block.Turning.Mirrored ? "m" : "")}");

    /// <summary>Which house stands on a plot: this number, divided by how many there are to choose from, leaves the place of one of them.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="plot">The plot in it.</param>
    /// <param name="swapped">The block that has been swapped in there since, if one has.</param>
    public virtual ulong Of(Cell cell, Plot plot, TurnedBlock? swapped) => Draw($"{cell}/{plot.Name}/{(swapped is null ? "" : swapped.Block.Name)}");

    /// <summary>A number for this purpose in this town. It is the same on every machine.</summary>
    protected ulong Draw(string purpose)
    {
        ulong mixed = unchecked(name + Hash(purpose) * 0x9E3779B97F4A7C15);
        mixed = unchecked((mixed ^ mixed >> 30) * 0xBF58476D1CE4E5B9);
        mixed = unchecked((mixed ^ mixed >> 27) * 0x94D049BB133111EB);
        return mixed ^ mixed >> 31;
    }

    private static ulong Hash(string text)
    {
        ulong hash = Start;
        foreach (char letter in text) hash = unchecked((hash ^ letter) * Step);
        return hash;
    }
}
