using System.Numerics;
using System.Text.Json;
using Crossroads.Battles;
using Crossroads.Saving;
using Heart = RustyWorlds.Actors.Heart;

namespace Crossroads.Tests.Battles;

/// <summary>What a company is, and how two of them wear each other down while nobody looks (#13234).</summary>
public sealed class CompanyTests
{
    private static Company Of(string name, int full = 40, int? leader = 1) => new(new(name, "red", "foot", full) { Powder = 400, Leader = leader });

    private static List<int> All(Company company)
    {
        List<int> who = [];
        company.Standing(who);
        return who;
    }

    [Fact]
    public void Who_has_fallen_is_the_one_who_is_missing_and_nobody_falls_twice()
    {
        Company company = Of("Hanna's", 10);
        Assert.True(company.Falls(3, Gone.Dead, 5));
        Assert.False(company.Falls(3, Gone.LightlyHurt, 6));
        Assert.Equal((9, false, new Fallen(3, Gone.Dead, 5)), (company.Strength, company.Stands(3), Assert.Single(company.Fallen)));
        Assert.Equal([1, 2, 4, 5, 6, 7, 8, 9, 10], All(company));
        Assert.Throws<ArgumentOutOfRangeException>(() => company.Falls(11, Gone.Dead, 7));
    }

    [Fact]
    public void Only_the_lightly_hurt_and_those_who_ran_come_back()
    {
        Company company = Of("Hanna's", 10);
        foreach ((int number, Gone how) in ((int, Gone)[])[(2, Gone.Dead), (3, Gone.BadlyHurt), (4, Gone.LightlyHurt), (5, Gone.Ran)]) company.Falls(number, how, 1);
        Assert.Equal([false, false, true, true, false], ((int[])[2, 3, 4, 5, 6]).Select(company.Returns));
        Assert.Equal((8, 2), (company.Strength, company.Fallen.Count));
    }

    [Fact]
    public void Whoever_leads_is_one_of_them_and_their_fall_costs_more_heart()
    {
        Company led = Of("led", 10), same = Of("same", 10);
        led.Falls(1, Gone.Dead, 1);
        same.Falls(2, Gone.Dead, 1);
        Assert.Null(led.Leader);
        Assert.Equal(1, same.Leader);
        Assert.Equal(Company.HeartForTheLeader, same.Heart - led.Heart, 1e-5f);
        Assert.Throws<ArgumentException>(() => led.Follows(1));
        led.Follows(4);
        Assert.Equal(4, led.Leader);
    }

    /// <summary>Forty have one heart. When it breaks they are out of it until they have been in the camp for a while, and it says why.</summary>
    [Fact]
    public void Its_heart_breaks_and_finds_itself_again_in_the_camp()
    {
        Company company = Of("Hanna's");
        Assert.Equal(Heart.Steady, company.Looks(0));
        for (int number = 2; number <= 25; number++) company.Falls(number, Gone.LightlyHurt, 10);
        Assert.Equal(1 - Company.HeartForAll * 24 / 40, company.Heart, 1e-5f);
        company.Heartens(-.25f);
        Assert.Equal(Heart.Wavering, company.Looks(20));
        company.SeesThemRun();
        // Somebody who stands beside them and doesn't run is enough to hold them just there, and without them they break.
        company.Heartens(-.1f);
        Assert.Equal(Heart.Wavering, company.Looks(21, holds: .1f));
        Assert.Equal(Heart.Broken, company.Looks(22));
        Assert.Contains("how many are gone", company.WhyHeart);
        Assert.Contains("they saw others run", company.WhyHeart);

        // A better heart alone isn't enough: they have to be safe for a while.
        company.Heartens(1);
        Assert.Equal(1, company.Heart, 1e-5f);
        Assert.Equal(Heart.Broken, company.Looks(400));
        Assert.Equal(Heart.Broken, company.Looks(600, isSafe: true));
        Company saved = new(company.Read());
        Assert.Equal(Heart.Broken, saved.Looks(650, isSafe: true));
        Assert.Equal(Heart.Steady, saved.Looks(705, isSafe: true));
    }

    [Fact]
    public void The_less_steady_they_are_the_more_everything_takes_their_heart()
    {
        float before = -1;
        foreach (float steady in (float[])[0, .25f, .5f, .75f, 1])
        {
            Company company = new(Of("Hanna's").Read() with { Steady = steady });
            for (int number = 2; number <= 9; number++) company.Falls(number, Gone.Dead, 0);
            company.Heartens(-.05f);
            company.SeesThemRun();
            Assert.True(company.Heart > before, $"{steady}: {company.Heart} and not more than {before}");
            before = company.Heart;
            // It is theirs, and a save has it.
            Assert.Equal(steady, new Company(company.Read()).Steady);
            Assert.Equal(company.Heart, new Company(company.Read()).Heart, 5);
            // What goes well does everybody the same good.
            company.Heartens(.02f);
            Assert.Equal(before + .02f, company.Heart, 5);
        }
    }

    [Fact]
    public void Where_it_is_on_the_march_follows_from_the_time()
    {
        Company company = Of("Hanna's");
        company.SetsOut(new(100, 0), 10, 110);
        Assert.Equal(new Vector2(25, 0), company.Where(35));
        // It is sent elsewhere halfway, and sets out from there.
        company.SetsOut(new(50, 40), 60, 100);
        Assert.Equal((new Vector2(50, 0), new Vector2(50, 20)), (company.Where(60), company.Where(80)));
        company.Halts(100);
        Assert.Equal((new Vector2(50, 40), null), (company.At, company.March));
    }

    [Fact]
    public void A_save_has_all_of_it()
    {
        Company company = Of("Hanna's");
        company.Falls(7, Gone.Ran, 3);
        company.Fires(12);
        company.Tires(.25f);
        company.Order = new("hold", "the bridge", 2);
        company.SetsOut(new(100, 0), 10, 110);
        string text = JsonSerializer.Serialize(company.Read(), AsJson.Whole);
        Assert.Equal(text, JsonSerializer.Serialize(new Company(JsonSerializer.Deserialize<CompanyState>(text, AsJson.Whole)!).Read(), AsJson.Whole));
    }

    [Fact]
    public void The_same_turn_says_the_same_and_changes_nothing()
    {
        Company red = Of("red"), blue = Of("blue");
        List<Hit> once = [], again = [], other = [];
        int differ = 0;
        for (int turn = 0; turn < 50; turn++)
        {
            Wear.WhoFalls(7, (red, All(red)), (blue, All(blue)), new(Fight.Volley, 40), turn, once);
            Wear.WhoFalls(8, (red, All(red)), (blue, All(blue)), new(Fight.Volley, 40), turn, other);
            Wear.WhoFalls(7, (red, All(red)), (blue, All(blue)), new(Fight.Volley, 40), turn, again);
            Assert.Equal(once, again);
            Assert.Equal(once.Count, once.Select(hit => hit.Number).Distinct().Count());
            if (!once.SequenceEqual(other)) differ++;
        }
        Assert.InRange(differ, 30, 50);
        Assert.Equal((40, 40), (red.Strength, blue.Strength));
    }

    [Fact]
    public void Only_those_who_take_part_strike_or_fall()
    {
        Company red = Of("red"), blue = Of("blue");
        List<Hit> hits = [];
        HashSet<int> hit = [];
        for (int turn = 0; turn < 400; turn++)
        {
            Wear.WhoFalls(1, (red, All(red)), (blue, [5, 9]), new(Fight.Close), turn, hits);
            hit.UnionWith(hits.Select(one => one.Number));
            Wear.WhoFalls(1, (red, []), (blue, All(blue)), new(Fight.Close), turn, hits);
            Assert.Empty(hits);
        }
        Assert.Equal([5, 9], hit.Order());
    }

    /// <summary>A round that is cut in two brings down as many as a whole one, on the average.</summary>
    [Fact]
    public void Part_of_a_round_counts_for_its_share()
    {
        Company red = Of("red"), blue = Of("blue");
        double Falls(params float[] shares)
        {
            List<Hit> hits = [];
            int sum = 0;
            for (int turn = 0; turn < 4000; turn++)
                for (int i = 0; i < shares.Length; i++)
                {
                    Wear.WhoFalls((ulong)i, (red, All(red)), (blue, All(blue)), new(Fight.Close), turn, hits, shares[i]);
                    sum += hits.Count;
                }
            return sum / 4000d;
        }
        double whole = Falls(1);
        Assert.InRange(Falls(1 / 3f, 2 / 3f) / whole, .93, 1.07);
        Assert.Equal(0, Falls(0));
    }

    [Fact]
    public void Distance_cover_smoke_and_a_narrow_place_all_spare_people()
    {
        Between open = new(Fight.Volley, 60);
        float all = Wear.Chance(open);
        Assert.True(Wear.Chance(open with { Metres = 120 }) < all / 2);
        Assert.Equal(all * .3f, Wear.Chance(open with { Cover = .7f }), 1e-6f);
        Assert.InRange(Wear.Chance(open with { Sight = 0 }), all * .3f, all * .4f);
        Company red = Of("red"), blue = Of("blue");
        List<Hit> hits = [];
        int wide = 0, narrow = 0;
        for (int turn = 0; turn < 2000; turn++)
        {
            Wear.WhoFalls(3, (red, All(red)), (blue, All(blue)), new(Fight.Close), turn, hits);
            wide += hits.Count;
            Wear.WhoFalls(3, (red, All(red)), (blue, All(blue)), new(Fight.Close, Abreast: 8), turn, hits);
            narrow += hits.Count;
        }
        Assert.InRange(narrow / (double)wide, .17, .24);
    }
}
