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

/// <summary>Who puts the fire out.</summary>
internal enum Who { Nobody, Two, Six }

/// <summary>What came of one fire: for each part of both houses when it caught and when it was gone, in seconds from the first flame, or null.</summary>
internal sealed record Burnt(double?[] Caught, double?[] Gone, double Over)
{
    private static readonly int parts = HouseMap.Parts.Length;
    private static double Longest(FirePace pace) => 1800 * Math.Max(pace.Burns, pace.Catches);

    /// <summary>Nobody, the two with their buckets, or six with a pump who live there and see it when the first of those two would.</summary>
    private static Helper[] Come(Who helps) => helps switch { Who.Two => Helper.Two, Who.Six => [Helper.Firemen with { From = null, Sees = 75 }], _ => [] };

    /// <summary>One fire to its end, with the player beside it all the time.</summary>
    internal static Burnt Near(ulong seed, string part, Who helps, FirePace pace, double? rains = null)
    {
        using Blaze blaze = new(seed, helpers: Come(helps), pace: pace);
        blaze.Do(() => blaze.Game.Rains = rains <= 0);
        // The thatch is wet by then.
        blaze.Play(20, Blaze.There);
        blaze.Torch(0, part);
        blaze.Play(8 * pace.Catches, Blaze.There);
        if (rains > 0)
        {
            blaze.Play(rains.Value - 8, Blaze.There);
            blaze.Do(() => blaze.Game.Rains = true);
        }
        while (blaze.Game.AnythingBurns && blaze.Game.Clock.Now < Longest(pace)) blaze.Play(1, Blaze.There);
        return Of(blaze.Game);
    }

    /// <summary>The same with nobody there.</summary>
    internal static Burnt Far(ulong seed, string part, FarFire far, Who helps, FirePace pace, double? rains = null)
    {
        HousesGame game = new(far: far, seed: seed, helpers: Come(helps), pace: pace) { Rains = rains <= 0 };
        game.Light(game.SiteOf(0).Part(part));
        if (rains > 0)
        {
            game.Pass(rains.Value);
            game.Rains = true;
        }
        game.Pass(Longest(pace));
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
/// How the two houses burn when somebody is there and when nobody is. By itself it burns a few. For numbers to go by, set HOUSE_FIRES to a hundred: a quarter as many then burn
/// with timber that lasts ten times as long, since the rule for far away has to hold for both.
/// </summary>
public sealed class FireCounts(ITestOutputHelper says)
{
    private static readonly int Fires = int.Parse(Environment.GetEnvironmentVariable("HOUSE_FIRES") ?? "2", CultureInfo.InvariantCulture);
    private static readonly string[] Lit = [HouseMap.Front, HouseMap.Back, HouseMap.UpperBack];

    private sealed record Fired(Who Helps, FirePace Pace, Burnt[] Near);

    /// <summary>
    /// Finds the numbers of the rule for far away (<see cref="FarFire"/>) from fires that somebody stands beside, and says how well they do on others. Run it again whenever
    /// those have changed: what it says at the end goes into <see cref="FarFire"/>. It fits to one half of the fires and compares with the other.
    /// With people at work it only looks for what their water does, and leaves the fire as it is. HOUSE_TRIES says how many sets of numbers it tries: with 0 it only compares.
    /// </summary>
    [Theory]
    [InlineData(nameof(Who.Nobody))]
    [InlineData(nameof(Who.Two), nameof(Who.Six))]
    public void Fits_far_to_near(params string[] helpers)
    {
        Who[] all = [.. helpers.Select(Enum.Parse<Who>)];
        bool works = all[0] != Who.Nobody;
        Fired[] fires = [.. all.SelectMany(who => Fires < 20 ? (Fired[])[Near(who, new(), Fires)] : [Near(who, new(), Fires), Near(who, new(Burns: 10), Fires / 4)])];
        int tries = Environment.GetEnvironmentVariable("HOUSE_TRIES") is string so ? int.Parse(so, CultureInfo.InvariantCulture) : Fires < 20 ? 20 : 1500;
        FarFire now = new();
        (double Off, FarFire Values) best = (Off(fires, 0, now), now);
        Say($"{string.Join(" and ", all)} at work. As it is it is off by {best.Off:0.000}, and by {Off(fires, 1, now):0.000} on the other half: {now}");
        Judge(fires, now);
        for (int i = 0; i < tries; i++)
        {
            // First from far about, then ever closer to the best.
            double wide = Math.Max(.03, .5 * (1 - i / (tries * .8)));
            int draw = 0;
            FarFire was = best.Values, values = works ? was with { Douses = Near(was.Douses, 10, 120), Share = Near(was.Share, .05, .6), Regains = Near(was.Regains, 15, 400), Again = Near(was.Again, 20, 1500), Smoulders = Near(was.Smoulders, 100, 8000) } : new(Near(was.Walls, 60, 200), Near(was.Grows, 5, 200), Near(was.GrowsAlone, 200, 1500), Near(was.Roofs, 20, 90), Near(was.RoofGrows, 5, 90), Near(was.RoofGrowsAlone, 20, 400), Near(was.Up, 5, 60), Near(was.Eaves, 5, 120), Near(was.Beside, 40, 250), Near(was.Down, 5, 400), Near(was.Over, 5, 400), (int)Math.Round(Near(was.Many, 2, 6)), Near(was.Well, 5, 200), was.Douses, was.Share, was.Spreads, was.Regains, was.Again, was.Smoulders);
            double off = Off(fires, 0, values);
            if (off < best.Off) best = (off, values);

            double Near(double value, double from, double to) => Math.Clamp(value + (Dice.Of(77, (ulong)i, (ulong)draw++) - .5) * wide * (to - from), from, to);
        }
        Say($"The best is off by {best.Off:0.000}, and by {Off(fires, 1, best.Values):0.000} on the other half: {best.Values}");
        Judge(fires, best.Values);
    }

    /// <summary>How well the rule does at a pace it wasn't set by. HOUSE_PACE says which, as "4,1" for timber that lasts four times as long. Without it nothing is burned here.</summary>
    [Fact]
    public void At_another_pace()
    {
        if (Environment.GetEnvironmentVariable("HOUSE_PACE")?.Split(',') is not [var burns, var catches]) return;
        Judge([Near(Who.Nobody, new(double.Parse(burns, CultureInfo.InvariantCulture), double.Parse(catches, CultureInfo.InvariantCulture)), 12)], new());
    }

    /// <summary>
    /// The same in the rain, with the roof lit as well, and the roof in the dry to compare with. HOUSE_RAIN says how many of each are burned: without it nothing is. It fits what
    /// rain changes (<see cref="WetFire"/>) to one half and compares with the other.
    /// </summary>
    [Fact]
    public void In_the_rain()
    {
        if (Environment.GetEnvironmentVariable("HOUSE_RAIN") is not string many) return;
        string[] places = [HouseMap.RoofBack, HouseMap.UpperBack, HouseMap.Back, HouseMap.Front];
        Burnt[][] wet = [.. places.Select(part => Burn(part, 0))];
        Burnt[] dry = Burn(HouseMap.RoofBack, null);
        FarFire now = new();
        (double Off, WetFire Values) best = (Off(now.Wet, 0), now.Wet);
        Say($"As it is it is off by {best.Off:0.000}, and by {Off(now.Wet, 1):0.000} on the other half: {now.Wet}");
        Judge(now.Wet);
        for (int i = 0; i < 2500; i++)
        {
            double wide = Math.Max(.03, .6 * (1 - i / 2000d));
            int draw = 0;
            WetFire was = best.Values, values = new(Near(was.Lasts, 1, 4), Near(was.Under, .5, 4), Near(was.Down, .05, 3), Near(was.Over, .2, 20), Near(was.Drowns, 200, 5000), i % 3 == 0 ? 2 + (int)(Dice.Of(79, (ulong)i) * 3) : was.Many, Near(was.Well, .2, 4));
            double off = Off(values, 0);
            if (off < best.Off) best = (off, values);

            double Near(double value, double from, double to) => Math.Clamp(value * Math.Exp((Dice.Of(78, (ulong)i, (ulong)draw++) - .5) * wide * Math.Log(to / from)), from, to);
        }
        Say($"The best is off by {best.Off:0.000}, and by {Off(best.Values, 1):0.000} on the other half: {best.Values}");
        Judge(best.Values);
        Say($"In the dry:");
        Compare(HouseMap.RoofBack, dry, now, null);

        Burnt[] Burn(string part, double? rains) => Kept(string.Create(CultureInfo.InvariantCulture, $"{part.Replace(' ', '-')}-{(rains is null ? "dry" : "wet")}"), int.Parse(many, CultureInfo.InvariantCulture), i => Burnt.Near((ulong)i + 1, part, Who.Nobody, new(), rains));

        double Off(WetFire values, int half)
        {
            (double sum, int count) = (0, 0);
            for (int i = 0; i < places.Length; i++)
            {
                (double off, int parts) = OffOf([.. wet[i].Where((_, n) => n % 2 == half)], Away(places[i], now with { Wet = values }, 0, 1, 48));
                (sum, count) = (sum + off, count + parts);
            }
            return Math.Sqrt(sum / count);
        }

        void Judge(WetFire values)
        {
            for (int i = 0; i < places.Length; i++) Compare(places[i], wet[i], now with { Wet = values }, 0);
        }

        void Compare(string part, Burnt[] near, FarFire values, double? rains)
        {
            Burnt[] far = Away(part, values, rains, 1000, 300);
            Say($"{(rains is null ? "Dry" : "Rain")}, lit in the {part}: lost of the left {Lost(near, 0)} near, {Lost(far, 0)} far, of the right {Lost(near, 1)} near, {Lost(far, 1)} far. The right one caught {Over(near)} near, {Over(far)} far. Over after {near.Average(one => one.Over):0} s near, {far.Average(one => one.Over):0} s far");
            for (int i = 0; i < HouseMap.Parts.Length * 2; i++) Say($"    {(i < HouseMap.Parts.Length ? "left" : "right")} {HouseMap.Parts[i % HouseMap.Parts.Length].Name}: near {When(near, i)}, far {When(far, i)}");
        }

        static Burnt[] Away(string part, FarFire values, double? rains, int from, int howMany)
        {
            Burnt[] all = new Burnt[howMany];
            Parallel.For(0, howMany, i => all[i] = Burnt.Far((ulong)(from + i), part, values, Who.Nobody, new(), rains));
            return all;
        }

        static string Over(Burnt[] of) => string.Create(CultureInfo.InvariantCulture, $"{of.Count(one => one.Caught.Skip(HouseMap.Parts.Length).Any(at => at is not null)) * 100 / of.Length} in 100 times");
    }

    /// <summary>Rain and people at work together, near and far. It sets no number: rain has its own and water has its own. HOUSE_RAIN says how many of each are burned, and without it nothing is.</summary>
    [Theory]
    [InlineData(nameof(Who.Two))]
    [InlineData(nameof(Who.Six))]
    public void In_the_rain_with_people_at_work(string helpers)
    {
        if (Environment.GetEnvironmentVariable("HOUSE_RAIN") is not string many) return;
        Who helps = Enum.Parse<Who>(helpers);
        foreach (string part in Lit)
        {
            Burnt[] near = Kept($"{helps}-{part.Replace(' ', '-')}-wet", int.Parse(many, CultureInfo.InvariantCulture), i => Burnt.Near((ulong)i + 1, part, helps, new(), 0)), far = new Burnt[300];
            Parallel.For(0, far.Length, i => far[i] = Burnt.Far((ulong)(1000 + i), part, new(), helps, new(), 0));
            Say($"{helps} in the rain, lit in the {part}: lost of the left {Lost(near, 0)} near, {Lost(far, 0)} far, of the right {Lost(near, 1)} near, {Lost(far, 1)} far. Over after {near.Average(one => one.Over):0} s near, {far.Average(one => one.Over):0} s far");
        }
    }

    /// <summary>The fires near, on as many threads as there is work for. HOUSE_FIRES_FILE keeps them for the next time.</summary>
    private Fired Near(Who helps, FirePace pace, int many)
    {
        return new(helps, pace, Kept(string.Create(CultureInfo.InvariantCulture, $"{helps}-{pace.Burns}-{pace.Catches}"), many, i => Burnt.Near((ulong)i + 1, Lit[i % Lit.Length], helps, pace)));
    }

    private Burnt[] Kept(string name, int many, Func<int, Burnt> burn)
    {
        string? file = Environment.GetEnvironmentVariable("HOUSE_FIRES_FILE") is string kept ? $"{kept}-{name}.json" : null;
        if (file is not null && File.Exists(file)) return JsonSerializer.Deserialize<Burnt[]>(File.ReadAllText(file), AsJson.Whole)!;
        Stopwatch watch = Stopwatch.StartNew();
        Burnt[] near = new Burnt[many];
        Parallel.For(0, many, new() { MaxDegreeOfParallelism = 4 }, i => near[i] = burn(i));
        Say($"{watch.Elapsed.TotalSeconds:0} s for {many} fires near, {name}");
        if (file is not null) File.WriteAllText(file, JsonSerializer.Serialize(near, AsJson.Whole));
        return near;
    }

    private static Burnt[] Half(Burnt[] all, int which, int lit) => [.. all.Where((_, i) => i % Lit.Length == lit && (all.Length < 12 || which < 0 || i / Lit.Length % 2 == which))];

    private static Burnt[] Far(Who helps, int lit, FarFire far, FirePace pace, int from, int many)
    {
        Burnt[] all = new Burnt[many];
        Parallel.For(0, many, i => all[i] = Burnt.Far((ulong)(from + i), Lit[lit], far, helps, pace));
        return all;
    }

    /// <summary>How far the list is from the real fire: of each part how often it burns down, and when it catches and is gone, and when all is over.</summary>
    private double Off(Fired[] all, int half, FarFire values)
    {
        double sum = 0;
        int many = 0;
        foreach (Fired fired in all)
            for (int lit = 0; lit < Lit.Length; lit++)
            {
                Burnt[] real = Half(fired.Near, half, lit);
                if (real.Length == 0) continue;
                (double off, int parts) = OffOf(real, Far(fired.Helps, lit, values, fired.Pace, 1, 24), fired.Helps == Who.Nobody ? 8 : 2);
                (sum, many) = (sum + off, many + parts);
            }
        return Math.Sqrt(sum / many);
    }

    /// <param name="time">What the time it takes counts for. With people at work what they save counts for more.</param>
    private static (double Sum, int Parts) OffOf(Burnt[] real, Burnt[] list, double time = 8)
    {
        double sum = Math.Pow(Math.Log(list.Average(one => one.Over) / Math.Max(1, real.Average(one => one.Over))), 2) * time;
        for (int i = 0; i < HouseMap.Parts.Length * 2; i++)
        {
            double often = Often(real, i), its = Often(list, i);
            sum += Math.Pow(often - its, 2) * 2;
            if (often < .2 || its < .2) continue;
            foreach (Func<Burnt, double?> when in (Func<Burnt, double?>[])[one => one.Caught[i], one => one.Gone[i]])
            {
                double[] own = At(real, when), other = At(list, when);
                if (own.Length > 0 && other.Length > 0) sum += Math.Pow((Middle(own) - Middle(other)) / Math.Max(60, Middle(own)), 2);
            }
        }
        return (sum, HouseMap.Parts.Length * 2);
        static double Middle(double[] of) => of[of.Length / 2];
        static double[] At(Burnt[] all, Func<Burnt, double?> when) => [.. all.Select(when).Where(at => at is not null).Select(at => at!.Value).Order()];
    }

    private static double Often(Burnt[] all, int i) => all.Count(one => one.Gone[i] is not null) / (double)all.Length;

    /// <summary>For each speed and each place where it was lit: how much of each house is lost, and when it is over, near and far.</summary>
    private void Judge(Fired[] all, FarFire values)
    {
        foreach (Fired fired in all)
            for (int lit = 0; lit < Lit.Length; lit++)
            {
                Burnt[] near = Half(fired.Near, -1, lit);
                if (near.Length == 0) continue;
                Burnt[] far = Far(fired.Helps, lit, values, fired.Pace, 1000, 300);
                Say($"{fired.Helps}, {fired.Pace}, lit in the {Lit[lit]}: lost of the left {Lost(near, 0)} near, {Lost(far, 0)} far, of the right {Lost(near, 1)} near, {Lost(far, 1)} far. Over after {near.Average(one => one.Over):0} s near, {far.Average(one => one.Over):0} s far");
                for (int i = 0; i < HouseMap.Parts.Length * 2; i++) Say($"    {(i < HouseMap.Parts.Length ? "left" : "right")} {HouseMap.Parts[i % HouseMap.Parts.Length].Name}: near {When(near, i)}, far {When(far, i)}");
            }
    }

    private static string Lost(Burnt[] of, int house) => string.Create(CultureInfo.InvariantCulture, $"{Enumerable.Range(house * HouseMap.Parts.Length, HouseMap.Parts.Length).Average(i => Often(of, i)) * 100:0} in 100");
    private static string When(Burnt[] of, int i)
    {
        double[] caught = [.. of.Select(one => one.Caught[i]).OfType<double>().Order()], gone = [.. of.Select(one => one.Gone[i]).OfType<double>().Order()];
        return string.Create(CultureInfo.InvariantCulture, $"{(caught.Length == 0 ? double.NaN : caught[caught.Length / 2]):0} to {(gone.Length == 0 ? double.NaN : gone[gone.Length / 2]):0} s ({gone.Length * 100 / of.Length})");
    }

    private void Say(FormattableString what) => says.WriteLine(FormattableString.Invariant(what));
}
