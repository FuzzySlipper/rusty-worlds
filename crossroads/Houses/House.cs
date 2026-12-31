using RustyWorlds.Lasting;

namespace Crossroads.Houses;

/// <summary>
/// The cubes of one house as they are now. This is the only list of its damage: the fire near you writes into it what it has burnt, and what the clock's list decides far away is
/// taken out of it at once, so that a house is right before anybody sees it.
/// </summary>
internal sealed class House
{
    // What of a part may be missing before it is damaged, has a hole through it, or no longer stands.
    private const double Hurt = .04, Holed = .3, Hole = .38;
    /// <summary>So much of a part has to be missing for it to stand no longer.</summary>
    internal const double Falls = .6;
    /// <summary>How much of a part burns at once near you when the first of it is about to char.</summary>
    internal const double AtOnce = .25;
    /// <summary>For each house and part, its cubes in the order in which they go.</summary>
    private static readonly int[][][] Orders = [.. HouseMap.Houses.Select((_, house) => HouseMap.Parts.Select((_, part) => Order(house, part)).ToArray())];
    private readonly int[] built = new int[HouseMap.Parts.Length], left = new int[HouseMap.Parts.Length], charred = new int[HouseMap.Parts.Length];
    private readonly Of[] cubes = new Of[HouseMap.Built.Length];

    internal House(int number, string? saved = null)
    {
        Number = number;
        for (int i = 0; i < cubes.Length; i++)
        {
            (Of of, byte part) = HouseMap.Built[i];
            if (of == Of.Nothing) continue;
            built[part]++;
            left[part]++;
            cubes[i] = of;
        }
        if (saved is null) return;
        for (int i = 0; i < cubes.Length; i++) if (cubes[i] != Of.Nothing) Is(i, saved[i] switch { '.' => Of.Nothing, 'c' => Of.Char, _ => cubes[i] });
    }

    internal int Number { get; }
    internal string Name => HouseMap.Houses[Number].Name;
    internal Of this[int cube] => cubes[cube];

    /// <summary>A cube is of something else now, or gone. Nothing comes back this way.</summary>
    /// <returns>Whether that is new.</returns>
    internal bool Is(int cube, Of now)
    {
        Of was = cubes[cube];
        if (was == now || was == Of.Nothing || now is not (Of.Char or Of.Nothing)) return false;
        int part = HouseMap.Built[cube].Part;
        if (was == Of.Char) charred[part]--;
        if (now == Of.Char) charred[part]++;
        else left[part]--;
        cubes[cube] = now;
        return true;
    }

    /// <summary>How many cubes a part was built of.</summary>
    internal int Built(int part) => built[part];

    /// <summary>How much of a part is missing, from nothing to 1.</summary>
    internal double Missing(int part) => 1 - left[part] / (double)built[part];

    /// <summary>How far a part has burnt, from nothing to 1, when it falls: first it goes black, then it goes.</summary>
    internal double Spent(int part) => Math.Min(1, .4 * (1 - (left[part] - charred[part]) / (double)built[part]) + .6 * Missing(part) / Falls);

    /// <summary>How far a part is of which so many cubes burn and nothing is black yet. When a quarter of it burns the first of it is about to char.</summary>
    internal double Alight(int part, int cubes) => Math.Min(1, cubes / (built[part] * AtOnce)) * FarFire.Blackens;

    /// <summary>How many cubes of a part burn that is so far: the same the other way round, and never more than a quarter of it.</summary>
    internal int AlightAt(int part, double much) => (int)Math.Ceiling(Math.Min(1, much / FarFire.Blackens) * built[part] * AtOnce);

    /// <summary>What the cubes say of a part.</summary>
    internal Left StateOf(int part) => Missing(part) switch
    {
        >= Falls => Left.Gone,
        >= Holed => Left.Through,
        >= Hurt => Left.Damaged,
        _ => charred[part] > left[part] / 3 ? Left.Damaged : Left.Whole,
    };

    /// <summary>
    /// Takes out of a part what has to be missing for it to be so, and tells of each cube. A hole is always the same for the same house, and a larger one has the smaller in it. Of
    /// walls on the ground that are gone some black stumps are left.
    /// </summary>
    internal void Cut(int part, Left now, Action<int, Of> tell)
    {
        if (now == Left.Whole) return;
        int[] order = Orders[Number][part];
        // The stumps come last in the order, and what is only damaged is black here and there.
        int stumps = part < 2 ? order.Length / 12 : 0, gone = now switch { Left.Gone => order.Length - stumps, Left.Through => (int)(order.Length * Hole), _ => 0 };
        // About a hole it is black for half as far again. What a fire has been at longer is black by the fire.
        int black = now switch { Left.Damaged => order.Length / 2, Left.Through => gone * 3 / 2, _ => order.Length };
        for (int i = 0; i < black; i++)
        {
            Of next = i < gone ? Of.Nothing : Of.Char;
            if (Is(order[i], next)) tell(order[i], next);
        }
    }

    /// <summary>It is built up again as it was, part by part.</summary>
    internal void Mend(int part, Action<int, Of> tell)
    {
        for (int i = 0; i < cubes.Length; i++)
        {
            (Of of, byte its) = HouseMap.Built[i];
            if (of == Of.Nothing || its != part || cubes[i] == of) continue;
            if (cubes[i] == Of.Nothing) left[part]++;
            else charred[part]--;
            tell(i, cubes[i] = of);
        }
    }

    /// <summary>Every cube in a letter, for a save.</summary>
    internal string Written() => string.Create(cubes.Length, cubes, (text, from) =>
    {
        for (int i = 0; i < text.Length; i++) text[i] = from[i] switch { Of.Nothing => '.', Of.Char => 'c', _ => 'w' };
    });

    private static int[] Order(int house, int part) =>
        [.. Enumerable.Range(0, HouseMap.Built.Length).Where(i => HouseMap.Built[i] is var (of, its) && of != Of.Nothing && its == part)
            .OrderBy(i => (part < 2 && i / HouseMap.Wide % HouseMap.High == 0 ? 1 : 0) + Uneven(house, i)).ThenBy(i => i)];

    /// <summary>From 0 to 1, much the same for cubes beside each other, so that a hole is a hole and not a sieve.</summary>
    private static double Uneven(int house, int cube)
    {
        int x = cube % HouseMap.Wide, y = cube / HouseMap.Wide % HouseMap.High, z = cube / (HouseMap.Wide * HouseMap.High);
        double sum = 0;
        for (int i = 0; i < 8; i++)
        {
            double fx = x / 4d % 1, fy = y / 4d % 1, fz = z / 4d % 1;
            double weight = ((i & 1) == 0 ? 1 - fx : fx) * ((i & 2) == 0 ? 1 - fy : fy) * ((i & 4) == 0 ? 1 - fz : fz);
            sum += weight * Dice.Of((ulong)house, (ulong)(x / 4 + (i & 1)), (ulong)(y / 4 + (i >> 1 & 1)), (ulong)(z / 4 + (i >> 2 & 1)));
        }
        return sum;
    }
}

/// <summary>Throws that follow from what they are for, and not from who has thrown before.</summary>
internal static class Dice
{
    /// <summary>From 0 up to 1.</summary>
    internal static double Of(params ReadOnlySpan<ulong> what)
    {
        ulong mixed = 0x9E3779B97F4A7C15;
        foreach (ulong one in what)
        {
            mixed = (mixed ^ one) * 0xBF58476D1CE4E5B9;
            mixed ^= mixed >> 27;
            mixed *= 0x94D049BB133111EB;
            mixed ^= mixed >> 31;
        }
        return (mixed >> 11) / (double)(1UL << 53);
    }
}
