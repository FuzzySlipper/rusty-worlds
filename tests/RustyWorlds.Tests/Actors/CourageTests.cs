using System.Text.Json;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>One heart in a fight (docs/minds.md, "Courage"), without a game around it.</summary>
public sealed class CourageTests
{
    private const float Step = 1f / 60;

    private static Worth Sum(float number) => Worth.Of(number, "so it is");

    private static void Passes(Courage one, float seconds, float number, bool safe = false)
    {
        for (int i = 0; i < MathF.Round(seconds / Step); i++) if (one.Step(Step, safe)) one.Look(Sum(number));
    }

    [Theory]
    [InlineData(55, Heart.Steady)]
    [InlineData(40, Heart.Steady)]
    [InlineData(39.9f, Heart.Wavering)]
    [InlineData(20, Heart.Wavering)]
    [InlineData(-30, Heart.Wavering)]
    public void The_sum_says_how_it_stands(float number, Heart stands)
    {
        Courage one = new(new());
        Assert.Equal(stands != Heart.Steady, one.Look(Sum(number)));
        Assert.Equal(stands, one.Is);
    }

    /// <summary>However much comes at once, they waver first, for as long as it takes to see it. Then nobody has to ask them: they are told when to look.</summary>
    [Fact]
    public void Nobody_breaks_before_they_have_wavered()
    {
        Courage one = new(new() { WaversFor = .8f });
        one.Look(Sum(5));
        Assert.Equal(.8f, one.Until, 4);
        Passes(one, .7f, 5);
        one.Look(Sum(5));
        Assert.Equal(Heart.Wavering, one.Is);
        Passes(one, .15f, 5);
        Assert.Equal((Heart.Broken, 1), (one.Is, one.Broke));
        Assert.Equal(float.PositiveInfinity, one.Until);
    }

    [Fact]
    public void A_wound_that_heals_gives_back_what_it_took_but_nobody_changes_to_and_fro_at_the_line()
    {
        Courage one = new(new() { Clearly = 5 });
        one.Look(Sum(35));
        for (int i = 0; i < 20; i++) Assert.False(one.Look(Sum(i % 2 == 0 ? 44 : 38)));
        Assert.True(one.Look(Sum(45)));
        Assert.Equal(Heart.Steady, one.Is);
    }

    /// <summary>What they haven't seen doesn't weigh on them. Each sees it at a moment of their own.</summary>
    [Fact]
    public void They_go_by_what_they_have_seen()
    {
        Courage one = new(new());
        one.Sees(Loss.Fell, .5f);
        one.Sees(Loss.Leader, .25f);
        Assert.Equal((0, 0, .25f), (one.Of(Loss.Fell), one.Of(Loss.Leader), one.Until));
        Assert.False(one.Step(.2f));
        Assert.True(one.Step(.05f));
        Assert.Equal((0, 1), (one.Of(Loss.Fell), one.Of(Loss.Leader)));
        Assert.True(one.Step(1));
        Assert.Equal((1, 1), (one.Of(Loss.Fell), one.Of(Loss.Leader)));
        Assert.False(one.Step(1));
    }

    /// <summary>Whoever has broken comes back once they are safe, have rested and are clearly above the line, and once only.</summary>
    [Fact]
    public void They_find_their_heart_again_once()
    {
        Courage one = new(new() { WaversFor = 0, Rests = 6, Returns = 1 });
        one.Look(Sum(10));
        Assert.Equal(Heart.Broken, one.Is);
        Passes(one, 5, 60, safe: true);
        Assert.False(one.Look(Sum(60)));
        // Somebody comes after them, and it begins anew.
        Passes(one, 1, 60);
        Passes(one, 5.5f, 60, safe: true);
        Assert.False(one.Look(Sum(60)));
        Passes(one, 1, 60, safe: true);
        Assert.False(one.Look(Sum(42)));
        Assert.True(one.Look(Sum(60)));
        one.Look(Sum(10));
        Passes(one, 60, 60, safe: true);
        Assert.False(one.Look(Sum(100)));
        Assert.Equal((Heart.Broken, 2), (one.Is, one.Broke));
    }

    [Fact]
    public void Whoever_has_nowhere_to_go_fights_on_and_never_wavers_again()
    {
        Courage one = new(new() { WaversFor = 0 });
        one.Look(Sum(10));
        one.Stands();
        Assert.False(one.Look(Sum(-100)));
        Assert.Equal((Heart.Steady, true), (one.Is, one.FightsOn));
        Assert.StartsWith("they have nowhere to go", one.Why());
    }

    [Fact]
    public void It_says_why()
    {
        Courage one = new(new());
        Assert.Null(one.Why());
        one.Look(Worth.Of(55, "a raider").And(-20, "his wounds").And(0, "nothing"));
        Assert.Equal("wavering, 35: a raider 55, his wounds -20", one.Why());
    }

    /// <summary>The same in steps of any length, and with a save after each of them.</summary>
    [Theory]
    [InlineData(1f / 60, false)]
    [InlineData(1f / 30, false)]
    [InlineData(1f / 60, true)]
    public void Steps_and_saves_change_nothing(float step, bool saves)
    {
        Courage one = new(new() { Rests = 2 });
        one.Sees(Loss.Fell, .5f);
        one.Sees(Loss.Leader, 1);
        List<string> came = [];
        for (int i = 1; i <= MathF.Round(8 / step); i++)
        {
            if (saves)
            {
                CourageState state = JsonSerializer.Deserialize<CourageState>(JsonSerializer.Serialize(one.State))!;
                one = new(new() { Rests = 2 }) { State = state };
            }
            float at = i * step;
            bool news = one.Step(step, at > 4), beat = i % MathF.Round(.5f / step) == 0;
            if ((news || beat) && one.Look(Sum(at > 4 ? 70 : 55 - 15 * one.Of(Loss.Fell) - 25 * one.Of(Loss.Leader)))) came.Add($"{one.Is} {at:0.00}");
        }
        // The leader is seen to fall at the first second, and it takes .8 seconds from when he wavers until he breaks.
        Assert.Equal(["Wavering 1.00", "Broken 1.80", "Steady 6.00"], came);
    }

    [Fact]
    public void It_makes_no_new_memory() => Memory.None(() =>
    {
        Courage one = new(new());
        one.Sees(Loss.Fell, .1f);
        one.Step(1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
        {
            if (i % 100 == 0) one.Sees(Loss.Fell, .1f);
            one.Step(Step);
            one.Look(Worth.Of(55, "a raider").And(-one.Of(Loss.Fell), "he saw them fall"));
        }
        return GC.GetAllocatedBytesForCurrentThread() - before;
    });

    [Fact]
    public void Lines_that_make_no_sense_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Courage(new() { Breaks = 50 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Courage(new() { Returns = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Courage(new()).Sees(Loss.Ran, float.NaN));
    }
}
