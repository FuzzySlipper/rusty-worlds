using RustyWorlds.Loading;

namespace RustyWorlds.Tests.Loading;

public sealed class LoadingScreenTests
{
    /// <summary>
    /// The update that opens it does no work, each one after that does one step, and the last keeps the screen while the first picture is drawn.
    /// </summary>
    [Fact]
    public void It_is_there_before_the_work_begins_and_until_the_picture_is_drawn()
    {
        LoadingScreen screen = new();
        List<string> done = [];
        int left = 3;
        Assert.False(screen.Update());
        Assert.True(screen.Open("To the parish",
        [
            new("It is made ready", () => done.Add("made")),
            new("The ground is loading", () => done.Add("began"), () => --left > 1 ? LoadingShare.Unknown : left == 1 ? LoadingShare.Of(.5) : LoadingShare.Over),
            new("You arrive", () => done.Add("came")),
        ], _ => Assert.Fail("Nothing failed.")));
        Assert.Empty(done);
        Assert.Equal(new("To the parish", "It is made ready", 0), screen.Facts);
        Assert.Equal("To the parish: It is made ready.", screen.InWords);

        List<LoadingFacts?> shown = [];
        while (screen.Update()) shown.Add(screen.Facts);
        Assert.Equal(["made", "began", "came"], done);
        Assert.Equal(
        [
            new("To the parish", "The ground is loading", 1d / 3),
            // The work beside the game says nothing of how far it is, then that half is done, and then that it is over.
            new("To the parish", "The ground is loading", null),
            new("To the parish", "The ground is loading", .5),
            new("To the parish", "You arrive", 2d / 3),
            new("To the parish", "You arrive", 1),
        ], shown);
        Assert.False(screen.IsOpen);
        Assert.Null(screen.InWords);
    }

    /// <summary>Whichever step fails, no other is begun, the screen is gone, and one can go somewhere else at once.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void A_step_that_fails_ends_it(int which, bool asItWaits)
    {
        LoadingScreen screen = new();
        List<int> begun = [];
        LoadingFailure? told = null;
        LoadingStep[] steps = [.. Enumerable.Range(0, 3).Select(i => new LoadingStep($"step {i}", () =>
        {
            begun.Add(i);
            if (i == which && !asItWaits) throw new InvalidOperationException("no");
        }, () => i == which && asItWaits ? throw new InvalidOperationException("no") : LoadingShare.Over))];
        screen.Open("There", steps, failure =>
        {
            Assert.False(screen.IsOpen);
            told = failure;
            Assert.True(screen.Open("Elsewhere", steps[..1], _ => { }));
        });
        for (int i = 0; told is null; i++)
        {
            Assert.True(i < 5);
            Assert.True(screen.Update());
        }
        Assert.Equal(Enumerable.Range(0, which + 1), begun);
        Assert.Equal(("There", $"step {which}", "no"), (told.Title, told.Step.Says, told.Why.Message));
        Assert.Equal("Elsewhere", screen.Facts!.Title);
    }

    /// <summary>A second click changes nothing. Whoever leaves the game takes the screen away, and no step comes after that.</summary>
    [Fact]
    public void One_thing_loads_at_a_time_and_it_can_be_called_off()
    {
        LoadingScreen screen = new();
        int done = 0;
        LoadingStep[] steps = [new("one", () => done++), new("two", () => { done++; screen.Close(); }), new("three", () => done++)];
        Assert.True(screen.Open("There", steps, _ => { }));
        Assert.False(screen.Open("Elsewhere", steps, _ => { }));
        Assert.Equal("There", screen.Facts!.Title);
        Assert.True(screen.Update());
        Assert.True(screen.Update());
        Assert.False(screen.IsOpen);
        Assert.False(screen.Update());
        Assert.Equal(2, done);
    }
}
