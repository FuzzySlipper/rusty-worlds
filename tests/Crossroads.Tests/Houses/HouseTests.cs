using Crossroads.Houses;
using RustyWorlds.Lasting;

namespace Crossroads.Tests.Houses;

/// <summary>The cubes of a house: that they make one, and that what is said of a part and what stands there agree.</summary>
public sealed class HouseTests
{
    [Fact]
    public void Every_part_has_cubes_and_the_whole_house_hangs_together_on_the_ground()
    {
        House house = new(0);
        for (int part = 0; part < HouseMap.Parts.Length; part++) Assert.True(HouseMap.Built.Count(one => one.Of != Of.Nothing && one.Part == part) > 20, HouseMap.Parts[part].Name);
        Assert.Empty(Hanging(house));
        Assert.Equal(HouseMap.UpperBack, HouseMap.Parts[HouseMap.Built[HouseMap.Index(HouseMap.Drawer.X, HouseMap.Drawer.Y, HouseMap.Drawer.Z)].Part].Name);
    }

    [Fact]
    public void A_person_can_walk_in_and_up_the_stair()
    {
        // In at the door, to the foot of the stair, and up it: each place needs seven free cubes over the floor, a person's height, and as much room as they are wide.
        for (int z = HouseMap.Deep - 1; z >= 17; z--) Assert.True(Free(9, 0, z) && Free(10, 0, z), $"at the door, {z}");
        for (int x = 9; x <= 17; x++) Assert.True(Free(x, 0, 17), $"to the stair, {x}");
        for (int step = 0; step <= 11; step++) Assert.True(Free(17, step + 1, 15 - step), $"on step {step}");
        for (int x = 4; x <= 17; x++) Assert.True(Free(x, 12, 4), $"upstairs, {x}");
    }

    [Fact]
    public void What_is_cut_out_is_what_the_cubes_say_afterwards()
    {
        for (int number = 0; number < 2; number++)
            for (int part = 0; part < HouseMap.Parts.Length; part++)
            {
                House house = new(number);
                Assert.Equal(Left.Whole, house.StateOf(part));
                foreach (Left now in (Left[])[Left.Damaged, Left.Through, Left.Gone])
                {
                    house.Cut(part, now, (_, _) => { });
                    Assert.True(now == house.StateOf(part), $"{HouseMap.Parts[part].Name} of {house.Name} should be {now} and is {house.StateOf(part)}, with {house.Missing(part):0.00} missing");
                }
                // The same in one go, cube for cube.
                House once = new(number);
                once.Cut(part, Left.Gone, (_, _) => { });
                Assert.Equal(house.Written(), once.Written());
            }
    }

    [Fact]
    public void When_a_part_is_gone_with_all_that_rests_on_it_nothing_hangs_in_the_air()
    {
        for (int part = 0; part < HouseMap.Parts.Length; part++)
        {
            House house = new(1);
            HashSet<string> gone = [HouseMap.Parts[part].Name];
            foreach (PartPlan other in HouseMap.Parts) if (other.RestsOn.Any(gone.Contains)) gone.Add(other.Name);
            foreach (string name in gone) house.Cut(Array.FindIndex(HouseMap.Parts, one => one.Name == name), Left.Gone, (_, _) => { });
            int hangs = Hanging(house).Count;
            Assert.True(hangs == 0, $"{hangs} cubes hang in the air without the {HouseMap.Parts[part].Name}: {string.Join(", ", Hanging(house).GroupBy(i => HouseMap.Parts[HouseMap.Built[i].Part].Name).Select(one => $"{one.Key} {one.Count()}"))}");
        }
    }

    [Fact]
    public void A_house_comes_back_from_a_save_and_from_mending_as_it_was()
    {
        House house = new(0);
        house.Cut(4, Left.Through, (_, _) => { });
        house.Cut(6, Left.Gone, (_, _) => { });
        House loaded = new(0, house.Written());
        Assert.Equal(house.Written(), loaded.Written());
        for (int part = 0; part < HouseMap.Parts.Length; part++) Assert.Equal((house.Missing(part), house.StateOf(part)), (loaded.Missing(part), loaded.StateOf(part)));
        loaded.Mend(4, (_, _) => { });
        loaded.Mend(6, (_, _) => { });
        Assert.Equal(new House(0).Written(), loaded.Written());
        Assert.Equal(Left.Whole, loaded.StateOf(6));
    }

    private static bool Free(int x, int y, int z)
    {
        for (int high = y; high < y + 7; high++) if (HouseMap.Built[HouseMap.Index(x, high, z)].Of != Of.Nothing) return false;
        return true;
    }

    /// <summary>The cubes that nothing connects with the ground, face to face.</summary>
    private static List<int> Hanging(House house)
    {
        HashSet<int> held = [];
        Queue<int> next = [];
        for (int z = 0; z < HouseMap.Deep; z++) for (int x = 0; x < HouseMap.Wide; x++) Reach(x, 0, z);
        while (next.TryDequeue(out int at))
        {
            int x = at % HouseMap.Wide, y = at / HouseMap.Wide % HouseMap.High, z = at / (HouseMap.Wide * HouseMap.High);
            foreach ((int dx, int dy, int dz) in ((int, int, int)[])[(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]) Reach(x + dx, y + dy, z + dz);
        }
        return [.. Enumerable.Range(0, HouseMap.Built.Length).Where(i => house[i] != Of.Nothing && !held.Contains(i))];

        void Reach(int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= HouseMap.Wide || y >= HouseMap.High || z >= HouseMap.Deep) return;
            int at = HouseMap.Index(x, y, z);
            if (house[at] != Of.Nothing && held.Add(at)) next.Enqueue(at);
        }
    }
}
