using Rusty.Engine;
using RustyWorlds.Loading;

namespace RustyWorlds.Tests.Loading;

/// <summary>The wait for the renderer, with a renderer whose word the test chooses.</summary>
public sealed class FirstPictureTests
{
    private const double Update = 1d / 60, Patience = 30;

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

    /// <summary>
    /// A count that doesn't move for as long as the game has patience stands. The player reads for how long, and it is waited for all the same. That is
    /// told once, with the numbers and the scene, and once more when it is over: when it moves, or when the player goes on.
    /// </summary>
    [Fact]
    public void A_count_that_stands_is_said_and_still_waited_for()
    {
        Try it = new() { Drawn = 514, Last = 631 };
        Assert.InRange(it.UntilItStands() * Update, Patience, Patience + .1);
        Assert.Equal("The picture has been standing still for 30 seconds. It can come back after some minutes. If it doesn't, start the game again.", it.Trouble);
        for (int i = 0; i < 60.5 * 60; i++) Assert.True(it.Next());
        Assert.Contains("for 90 seconds", it.Trouble);
        Assert.Equal("The loading screen of 'parish' waits for the Engine to have drawn the scene, and its count has stood at 514 of 631 for 30.0 s, after 30.0 s in all, with 0 pending and 0 failed.",
            Assert.Single(it.Told).InWords("parish"));

        it.Drawn = 600;
        Assert.True(it.Next());
        Assert.Null(it.Trouble);
        Assert.Matches("^The Engine gets on with 'parish' again: its count had stood for 90\\.[4-6] s and is at 600 of 631 now\\.$", it.Told[^1].InWords("parish"));
        it.UntilItStands();
        it.Drawn = 631;
        Assert.Equal((false, null), (it.Next(), it.Trouble));

        // The next scene is waited for anew.
        it.Last = 700;
        it.Begin();
        Assert.InRange(it.UntilItStands() * Update, Patience, Patience + .1);
        it.Leave();
        it.Leave();
        Assert.Null(it.Trouble);
        Assert.Equal("The loading screen of 'inn' was left without the Engine's word that the scene is drawn: its count had stood at 631 of 700 for 30.0 s.", it.Told[^1].InWords("inn"));
        Assert.Equal([Standstill.Began, Standstill.Moved, Standstill.Began, Standstill.Moved, Standstill.Began, Standstill.Left], it.Told.Select(one => one.Is));
    }

    /// <summary>Slow is not stuck: nothing is said for as long as the count moves within the time, and it is drawn in the end.</summary>
    [Fact]
    public void A_slow_machine_that_gets_on_is_waited_for()
    {
        Try it = new() { Last = 10 };
        it.Next();
        it.Next();
        for (; it.Drawn < 9; it.Drawn++)
            for (int updates = 0; updates < (Patience - 1) * 60; updates++) Assert.True(it.Next());
        Assert.True(it.Next());
        it.Drawn = 10;
        Assert.False(it.Next());
        Assert.Empty(it.Told);
    }

    /// <summary>After a long halt the renderer has its time all the same.</summary>
    [Fact]
    public void One_long_update_uses_up_no_patience()
    {
        Try it = new() { Drawn = 3, Last = 5 };
        it.Next();
        it.Next();
        it.Next(600);
        Assert.Null(it.Trouble);
    }

    /// <summary>On a machine so busy that an update takes most of a second, they wait no longer than on another.</summary>
    [Fact]
    public void Slow_updates_do_not_make_the_wait_longer()
    {
        Try it = new() { Drawn = 3, Last = 5 };
        Assert.InRange(it.UntilItStands(.8) * .8, Patience, Patience + 2);
    }

    private sealed class Try
    {
        private readonly FirstPicture picture;

        internal Try(int behind = 0)
        {
            picture = new(() => new(Drawn, Last, 0, 0), Told.Add) { Behind = behind };
            Begin();
        }

        internal ulong Drawn { get; set; }
        internal ulong Last { get; set; }
        internal string? Trouble => picture.Trouble;
        internal List<PictureStands> Told { get; } = [];

        internal void Begin() => picture.Begin();
        internal void Leave() => picture.Leave();

        internal bool Next(double seconds = Update) => picture.Waits(seconds);

        internal int UntilItStands(double seconds = Update)
        {
            for (int i = 0; i < 10_000; i++)
            {
                Assert.True(Next(seconds));
                if (Trouble is not null) return i;
            }
            throw new InvalidOperationException("It never stood.");
        }

        internal int UntilOver()
        {
            for (int i = 0; i < 10_000; i++) if (!Next()) return i;
            throw new InvalidOperationException("It never ended.");
        }
    }
}
