using Rusty.Engine;
using RustyWorlds.Loading;

namespace RustyWorlds.Tests.Loading;

/// <summary>The wait for the renderer, with a renderer whose word the test chooses.</summary>
public sealed class FirstPictureTests
{
    private const double Update = 1d / 60, Patience = 8;

    /// <summary>The number is the one at the second look, and what a scene brings after that is not waited for. Then it stays a few updates longer.</summary>
    [Fact]
    public void It_waits_for_what_the_scene_brought_and_no_more()
    {
        Try it = new(behind: 3) { Drawn = 4, Last = 5 };
        Assert.True(it.Next());
        it.Last = 7;
        Assert.True(it.Next());
        for (it.Last = 8; it.Last < 100; it.Last++) Assert.True(it.Next());
        it.Drawn = 7;
        Assert.Equal(3, it.UntilOver());
        Assert.False(it.Next());
        Assert.Empty(it.Told);
    }

    /// <summary>A count that never gets there holds nobody for longer than the game has patience, and that is told once, with the count, the time and the scene.</summary>
    [Fact]
    public void A_count_that_never_gets_there_is_given_up_and_told()
    {
        Try it = new() { Drawn = 514, Last = 631 };
        Assert.InRange(it.UntilOver() * Update, Patience, Patience + .1);
        for (int i = 0; i < 5; i++) Assert.False(it.Next());
        Assert.Equal("The loading screen of 'parish' went without the Engine's word that the scene is drawn: its count stood at 514 of 631 for 8.0 s, after 8.0 s in all, with 0 pending and 0 failed.",
            Assert.Single(it.Told).InWords("parish"));

        // The next scene is waited for anew.
        it.Begin();
        Assert.InRange(it.UntilOver() * Update, Patience, Patience + .1);
        Assert.Equal(2, it.Told.Count);
    }

    /// <summary>Slow is not stuck: it stays for as long as either number moves within the time, and is drawn in the end.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_slow_machine_that_gets_on_is_waited_for(bool allInOneNumber)
    {
        Try it = new() { Drawn = 0, Last = 10, Pending = 10 };
        it.Next();
        it.Next();
        for (int i = 0; i < 9; i++)
        {
            for (int updates = 0; updates < 7 * 60; updates++) Assert.True(it.Next());
            it.Pending--;
            if (!allInOneNumber) it.Drawn++;
        }
        Assert.True(it.Next());
        it.Drawn = 10;
        Assert.False(it.Next());
        Assert.Empty(it.Told);
    }

    /// <summary>What comes and goes beside it isn't getting on, or a scene that prepares something all the time would never let them in.</summary>
    [Fact]
    public void New_work_that_comes_and_goes_does_not_put_it_off()
    {
        Try it = new() { Drawn = 3, Last = 5 };
        it.Each = i => it.Pending = (uint)(1 + i % 3);
        Assert.InRange(it.UntilOver() * Update, Patience, Patience + .1);
        Assert.Single(it.Told);
    }

    /// <summary>After a long halt the renderer has its time all the same.</summary>
    [Fact]
    public void One_long_update_uses_up_no_patience()
    {
        Try it = new() { Drawn = 3, Last = 5 };
        it.Next();
        it.Next();
        Assert.True(it.Next(600));
        it.Drawn = 5;
        Assert.False(it.Next());
        Assert.Empty(it.Told);
    }

    /// <summary>On a machine so busy that an update takes most of a second, they wait no longer than on another.</summary>
    [Fact]
    public void Slow_updates_do_not_make_the_wait_longer()
    {
        Try it = new() { Drawn = 3, Last = 5 };
        double waited = 0;
        while (it.Next(.8)) waited += .8;
        Assert.InRange(waited, Patience, Patience + 2);
        Assert.InRange(Assert.Single(it.Told).Stood, Patience, Patience + .8);
    }

    private sealed class Try
    {
        private readonly FirstPicture picture;
        private int asked;

        internal Try(int behind = 0)
        {
            picture = new(() => new(Drawn, Last, Pending, 0), Patience, Told.Add, behind);
            Begin();
        }

        internal ulong Drawn { get; set; }
        internal ulong Last { get; set; }
        internal uint Pending { get; set; }
        internal Action<int>? Each { get; set; }
        internal List<PictureMissing> Told { get; } = [];

        internal void Begin() => picture.Begin();

        internal bool Next(double seconds = Update)
        {
            Each?.Invoke(asked++);
            return picture.Waits(seconds);
        }

        internal int UntilOver()
        {
            for (int i = 0; i < 10_000; i++) if (!Next()) return i;
            throw new InvalidOperationException("It never ended.");
        }
    }
}
