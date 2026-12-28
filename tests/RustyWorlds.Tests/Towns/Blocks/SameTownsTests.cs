using RustyWorlds.Towns.Blocks;

namespace RustyWorlds.Tests.Towns.Blocks;

/// <summary>A game that made up towns before Worlds could says its rules, its order and its dice, and has the same towns again (<see cref="LaidBefore"/>).</summary>
public sealed class SameTownsTests
{
    private static readonly LaidBefore Before = new();

    [Fact]
    public void They_are_the_same_block_for_block_and_house_for_house()
    {
        List<string> other = [];
        int many = 0;
        foreach (LaidBefore.Case was in LaidBefore.Towns)
        {
            many++;
            // Looking ahead finds these same towns, only sooner. Where the game's own search had run out of tries it can find another one, so those are searched for as the game did it, and a few others too.
            (BlockTown? town, string source, WhyNoTown? why) = Before.Make(was, looksAhead: !was.GaveUp && many % 40 != 0);
            string now = town is null ? why!.Says : $"{source}, {town.Shape.Arrival}: {Blocks(town)}", then = $"{was.Source}, {was.Arrival}: {was.Blocks}";
            if (now != then) other.Add($"{was.Key} {was.Columns}x{was.Rows}\n  was {then}\n  is  {now}");
            else if (Houses(town!) != was.Houses) other.Add($"{was.Key}, houses\n  was {was.Houses}\n  is  {Houses(town!)}");
        }
        Assert.True(other.Count == 0, $"{other.Count} of {many}\n{string.Join('\n', other.Take(8))}");
        Assert.Equal(460, many);
    }

    [Fact]
    public void They_are_the_same_after_blocks_have_been_swapped()
    {
        List<string> other = [];
        foreach (LaidBefore.Case was in LaidBefore.Swapped)
        {
            BlockTown town = Before.Make(was).Town!.With(was.Swaps.Split(' ').Select(one => one.Split(',')).Select(part =>
            {
                (string block, Turning turning) = LaidBefore.Parse(part[2]);
                return new BlockSwap(new(int.Parse(part[0], null), int.Parse(part[1], null)), block, turning);
            }));
            if (town.Swaps.Count != was.Swaps.Split(' ').Length || Houses(town) != was.Houses) other.Add($"{was.Key}\n  was {was.Houses}\n  is  {Houses(town)}");
        }
        Assert.True(other.Count == 0, string.Join('\n', other.Take(8)));
    }

    private static string Blocks(BlockTown town) => string.Join(' ', town.Shape.Cells.Select(one => LaidBefore.Variant(town[one.Cell])));
    private static string Houses(BlockTown town) => string.Join(' ', town.Houses.Select(house => house.House.Name));
}
