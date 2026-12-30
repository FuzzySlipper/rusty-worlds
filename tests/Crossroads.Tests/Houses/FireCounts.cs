using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Crossroads.Houses;
using Crossroads.Saving;
using RustyWorlds.Lasting;
using RustyWorlds.Playing;
using RustyWorlds.Time;
using Xunit.Abstractions;

namespace Crossroads.Tests.Houses;

/// <summary>What came of one fire: for each part of both houses when it caught and when it was gone, in seconds from the first flame, or null.</summary>
internal sealed record Burnt(double?[] Caught, double?[] Gone, double Over)
{
    /// <summary>How many times as long everything burns, near and far. HOUSE_SLOWER says it.</summary>
    internal static readonly float Slower = float.Parse(Environment.GetEnvironmentVariable("HOUSE_SLOWER") ?? "1", CultureInfo.InvariantCulture);
    private static readonly double Longest = 1800 * Slower;
    private static readonly int parts = HouseMap.Parts.Length;

    /// <summary>One fire to its end, with the player beside it all the time.</summary>
    internal static Burnt Near(ulong seed, string part, int neighbours)
    {
        using Blaze blaze = new(seed, neighbours: neighbours, slower: Slower);
        blaze.Torch(0, part);
        blaze.Play(8, Blaze.There);
        while (blaze.Game.AnythingBurns && blaze.Game.Clock.Now < Longest) blaze.Play(1, Blaze.There);
        return Of(blaze.Game);
    }

    /// <summary>The same with nobody there.</summary>
    internal static Burnt Far(ulong seed, string part, FarFire far, int neighbours, double piece = double.PositiveInfinity)
    {
        HousesGame game = new(far: far, seed: seed, neighbours: neighbours);
        game.Light(game.SiteOf(0).Part(part));
        game.Pass(Longest, piece);
        return Of(game);
    }

    private static Burnt Of(HousesGame game)
    {
        List<Happening> all = [];
        game.Happenings.Since(0, all);
        double?[] caught = new double?[parts * 2], gone = new double?[parts * 2];
        double over = 0;
        foreach (Happening one in all)
        {
            int which = -1;
            for (int house = 0; house < 2; house++)
                for (int i = 0; i < parts; i++)
                    if (game.SiteOf(house).Parts[i].ToString() == one.With) which = house * parts + i;
            if (which < 0) continue;
            if (one.What == HousesGame.Caught) caught[which] ??= one.At;
            if (one.What == HousesGame.Burnt) gone[which] ??= one.At;
            over = one.At;
        }
        double first = caught.Min() ?? 0;
        return new([.. caught.Select(at => at - first)], [.. gone.Select(at => at - first)], over - first);
    }
}

/// <summary>
/// How the two houses burn when somebody is there and when nobody is. By itself it burns a few. For numbers to go by, set HOUSE_FIRES to a hundred, and for fires that take as long as real ones HOUSE_SLOWER to ten.
/// </summary>
public sealed class FireCounts(ITestOutputHelper says)
{
    internal static readonly int Fires = int.Parse(Environment.GetEnvironmentVariable("HOUSE_FIRES") ?? "2", CultureInfo.InvariantCulture);
    private int neighbours;
    internal static readonly string[] Lit = [HouseMap.Front, HouseMap.Back, HouseMap.UpperBack];

    /// <summary>
    /// Finds the numbers of the rule for far away (<see cref="FarFire"/>) from fires that somebody stands beside, and says how well they do on others. Run it again whenever
    /// those have changed: what it says at the end goes into <see cref="FarFire"/>. It fits to one half of the fires and compares with the other.
    /// With the neighbours there it only looks for what a bucket does, and leaves the fire as it is.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Fits_far_to_near(int neighbours)
    {
        this.neighbours = neighbours;
        Stopwatch watch = Stopwatch.StartNew();
        Burnt[] near = Near();
        says.WriteLine($"With {neighbours} neighbours");
        says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{watch.Elapsed.TotalSeconds:0} s for {near.Length} fires near"));
        int tries = Fires < 20 ? 20 : 6000;
        FarFire now = new();
        now = now with { Walls = now.Walls * Burnt.Slower, Roofs = now.Roofs * Burnt.Slower, Small = now.Small * Burnt.Slower };
        (double Off, FarFire Values) best = (Off(near, 0, now), now);
        says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"as it is it is off by {best.Off:0.000}: {best.Values}"));
        for (int i = 0; i < tries; i++)
        {
            // First from anywhere, then ever closer about the best.
            double wide = Math.Max(.03, .8 * (1 - i / (tries * .8)));
            int draw = 0;
            FarFire was = best.Values, values = neighbours > 0 ? was with { Douses = Near(was.Douses, 0, 1), DousesLater = Near(was.DousesLater, 0, 1) } : new(Near(was.Walls, 40 * Burnt.Slower, 400 * Burnt.Slower), Near(was.Roofs, 10 * Burnt.Slower, 200 * Burnt.Slower), Near(was.Small, 30 * Burnt.Slower, 300 * Burnt.Slower), Near(was.First, .005, .3), Near(was.Up, .2, 1), Near(was.Beside, .02, 1), Near(was.Down, 0, .2), Near(was.Over, .02, 1), (int)Math.Round(Near(was.Many, 2, 7)), Near(was.Alone, 1, 14));
            double off = Off(near, 0, values);
            if (off < best.Off) best = (off, values);

            double Near(double value, double from, double to) => Math.Clamp(value + (Dice.Of(77, (ulong)i, (ulong)draw++) - .5) * wide * (to - from), from, to);
        }
        says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"the best is off by {best.Off:0.000}, and by {Off(near, 1, best.Values):0.000} on the other half: {best.Values}"));
        for (int lit = 0; lit < Lit.Length; lit++)
        {
            Burnt[] half = Half(near, 1, lit);
            if (half.Length == 0) continue;
            Say($"near, lit in the {Lit[lit]}", half);
            Say($"far, lit in the {Lit[lit]}", Far(lit, best.Values, 1000, 300));
        }
    }

    /// <summary>The fires near, on as many threads as there is work for. HOUSE_FIRES_FILE keeps them for the next time.</summary>
    private Burnt[] Near()
    {
        string? file = Environment.GetEnvironmentVariable("HOUSE_FIRES_FILE") is string kept ? $"{kept}-{neighbours}.json" : null;
        if (file is not null && File.Exists(file)) return JsonSerializer.Deserialize<Burnt[]>(File.ReadAllText(file), AsJson.Whole)!;
        Burnt[] near = new Burnt[Fires];
        Parallel.For(0, Fires, new() { MaxDegreeOfParallelism = 4 }, i => near[i] = Burnt.Near((ulong)i + 1, Lit[i % Lit.Length], neighbours));
        if (file is not null) File.WriteAllText(file, JsonSerializer.Serialize(near, AsJson.Whole));
        return near;
    }

    private static Burnt[] Half(Burnt[] all, int which, int lit) => [.. all.Where((_, i) => i % Lit.Length == lit && (all.Length < 12 || i / Lit.Length % 2 == which))];
    private Burnt[] Far(int lit, FarFire far, int from, int many) => [.. Enumerable.Range(from, many).Select(seed => Burnt.Far((ulong)seed, Lit[lit], far, neighbours))];

    /// <summary>How far the list is from the real fire: of each part how often it burns down, and when it catches and is gone.</summary>
    private double Off(Burnt[] near, int half, FarFire values)
    {
        double sum = 0;
        int many = 0;
        for (int lit = 0; lit < Lit.Length; lit++)
        {
            Burnt[] real = Half(near, half, lit);
            if (real.Length == 0) continue;
            Burnt[] list = Far(lit, values, 1, 40);
            for (int i = 0; i < HouseMap.Parts.Length * 2; i++)
            {
                double often = Often(real, i), its = Often(list, i);
                sum += Math.Pow(often - its, 2) * 2;
                many++;
                if (often < .2 || its < .2) continue;
                foreach (Func<Burnt, double?> when in (Func<Burnt, double?>[])[one => one.Caught[i], one => one.Gone[i]])
                {
                    double[] own = At(real, when), other = At(list, when);
                    if (own.Length > 0 && other.Length > 0) sum += Math.Pow((Middle(own) - Middle(other)) / Math.Max(60, Middle(own)), 2);
                }
            }
        }
        return Math.Sqrt(sum / many);
        static double Often(Burnt[] all, int i) => all.Count(one => one.Gone[i] is not null) / (double)all.Length;
        static double Middle(double[] of) => of[of.Length / 2];
        static double[] At(Burnt[] all, Func<Burnt, double?> when) => [.. all.Select(when).Where(at => at is not null).Select(at => at!.Value).Order()];
    }

    private void Say(string name, Burnt[] all)
    {
        says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: over after {all.Average(one => one.Over):0} s"));
        for (int i = 0; i < HouseMap.Parts.Length * 2; i++)
        {
            double[] caught = [.. all.Where(one => one.Caught[i] is not null).Select(one => one.Caught[i]!.Value).Order()], gone = [.. all.Where(one => one.Gone[i] is not null).Select(one => one.Gone[i]!.Value).Order()], lasts = [.. all.Where(one => one.Gone[i] is not null && one.Caught[i] is not null).Select(one => one.Gone[i]!.Value - one.Caught[i]!.Value).Order()];
            says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {(i < 8 ? "left" : "right")} {HouseMap.Parts[i % 8].Name,-12} caught {caught.Length * 100 / all.Length,3} in 100 {At(caught)}, gone {gone.Length * 100 / all.Length,3} in 100 {At(gone)}, from one to the other {At(lasts)}"));
        }
        static string At(double[] of) => of.Length == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{of[of.Length / 10]:0} {of[of.Length / 2]:0} {of[of.Length * 9 / 10]:0} s");
    }
}
