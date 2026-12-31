using System.Text.Json;
using RustyWorlds.Settling;

namespace RustyWorlds.Tests.Settling;

public sealed class AtWorkTests
{
    private const float Second = 1 / 60f;
    private const int Hammers = 7, Wipes = 8, Looks = 9;
    private const ulong Smith = 3;

    // The hammer is on its way down from .3 to .6.
    private static readonly Work Anvil = new(new(new Piece(Hammers, 1.2f, Least: 4, Most: 8) { Stops = [new(0, .3f), new(.6f, 1)] }), new(1, .8f));
    private static readonly Work Counter = new(new(new Piece(Wipes, 2.6f), new Piece(Looks, 2.8f)));

    private static void Go(ref AtWork one, Work work, float seconds, bool wants = true, bool ready = true, bool kept = false, float each = Second, ulong who = Smith)
    {
        for (int i = 0; i < MathF.Round(seconds / each); i++) one.Step(work, wants, ready, kept, who, each);
    }

    [Fact]
    public void TheyGetInWorkAndGetOut()
    {
        AtWork one = new();
        Go(ref one, Anvil, 2, ready: false);
        Assert.False(one.IsAt);
        Go(ref one, Anvil, .5f);
        Assert.Equal(Settles.GetsIn, one.Stage);
        Assert.Equal(.5f, one.Into, .02f);
        Go(ref one, Anvil, .6f);
        Assert.Equal((Settles.In, Hammers, false), (one.Stage, one.Does, one.Pauses));
        // The first blow begins at its beginning.
        Assert.InRange(one.Into, 0, .15f);
        Go(ref one, Anvil, 30);
        Assert.Equal((Settles.In, Hammers), (one.Stage, one.Does));
        Go(ref one, Anvil, 1.2f + .8f, wants: false);
        Assert.Equal(Settles.Out, one.Stage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NobodyStopsWithTheHammerOnItsWayDown(bool goes)
    {
        for (int moment = 0; moment < 72; moment++)
        {
            AtWork one = new();
            one.Put(true);
            Go(ref one, Anvil, 5 + moment * Second);
            float into = one.Into;
            for (int i = 0; i < 60 && !one.Pauses && one.Stage == Settles.In; i++)
            {
                into = one.Into;
                one.Step(Anvil, !goes, true, !goes, Smith, Second);
            }
            Assert.True(one.Pauses || one.Stage == Settles.GetsOut);
            // One picture on from the last one that was seen.
            float stopped = (into + Second / 1.2f) % 1;
            Assert.False(stopped is > .31f and < .59f, $"Stopped at {stopped:0.00} of a blow.");
        }
    }

    [Fact]
    public void TheyPauseForAsLongAsTheyAreSpokenToAndGoOnALittleLater()
    {
        AtWork one = new();
        one.Put(true);
        Go(ref one, Anvil, 5);
        Go(ref one, Anvil, 20, kept: true);
        Assert.Equal((Settles.In, true), (one.Stage, one.Pauses));
        Go(ref one, Anvil, 1);
        Assert.True(one.Pauses);
        // A second sentence, and the wait begins again.
        Go(ref one, Anvil, .2f, kept: true);
        Go(ref one, Anvil, 1.4f);
        Assert.True(one.Pauses);
        Go(ref one, Anvil, .2f);
        Assert.False(one.Pauses);
        Assert.InRange(one.Into, 0, .15f);
        Go(ref one, Anvil, 2, kept: true);
        Go(ref one, Anvil, .4f, wants: false);
        Assert.Equal((Settles.GetsOut, false), (one.Stage, one.Pauses));
    }

    [Fact]
    public void NobodyTakesUpTheirWorkWithAPause()
    {
        const int Rests = 1;
        Work rests = new(new(new Piece(Hammers, 1.2f, Often: 3, Least: 2, Most: 4), new Piece(Rests, 2.6f)), new(.3f, .3f));
        for (int who = 0; who < 40; who++)
        {
            AtWork one = new();
            Go(ref one, rests, .4f, who: (ulong)who);
            Assert.Equal((Settles.In, Hammers), (one.Stage, one.Does));
            Go(ref one, rests, who * .3f, who: (ulong)who);
            Go(ref one, rests, 3, kept: true, who: (ulong)who);
            Assert.True(one.Pauses);
            Go(ref one, rests, 1.6f, who: (ulong)who);
            Assert.Equal((false, Hammers), (one.Pauses, one.Does));
        }
    }

    [Fact]
    public void WhereNothingHasToBeGotIntoTheyJustBeginAndTakeTurns()
    {
        AtWork one = new();
        one.Step(Counter, true, true, false, Smith, Second);
        Assert.Equal(Settles.In, one.Stage);
        HashSet<int> seen = [];
        for (int i = 0; i < 1200; i++)
        {
            one.Step(Counter, true, true, false, Smith, Second);
            seen.Add(one.Does);
        }
        Assert.Equal([Wipes, Looks], seen.Order());
        one.Step(Counter, true, true, true, Smith, Second);
        Assert.True(one.Pauses);
        one.Step(Counter, false, true, true, Smith, Second);
        Assert.False(one.IsAt);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1 / 60f)]
    [InlineData(.37f)]
    public void WhatCannotBeBrokenOffAnywhereIsDoneToItsEnd(float each)
    {
        Work whole = new(new(new Piece(Hammers, 1, Most: 3) { Stops = [] }));
        for (int moment = 0; moment < 60; moment++)
        {
            AtWork one = new();
            one.Put(true);
            Go(ref one, whole, 2 + moment * Second);
            float left = 1 - one.Into, went = 0;
            for (; !one.Pauses && went < 3; went += each) one.Step(whole, true, true, true, Smith, each);
            Assert.True(one.Pauses);
            Assert.Equal(1, one.Into);
            Assert.InRange(went, left - .001f, left + each + .001f);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhoeverGoesOverToSomethingShorterStopsWhereThatAllowsIt(bool goes)
    {
        // The long one can be broken off only at its beginning, and the short one only in its second half.
        Work work = new(new(new Piece(Wipes, 4, Often: 2) { Stops = [new(0, .25f)] }, new Piece(Hammers, 1) { Stops = [new(.5f, 1)] }), new(3, 3));
        AtWork one = new();
        Go(ref one, work, 3.1f);
        Assert.Equal((Settles.In, Wipes), (one.Stage, one.Does));
        for (int i = 0; i < 600 && one.Into < .375f; i++) one.Step(work, true, true, false, Smith, Second);
        // To the end of the long one and a quarter into the other.
        one.Step(work, !goes, true, !goes, Smith, (1 - one.Into) * 4 + .25f);
        Assert.Equal((Settles.In, false, Hammers), (one.Stage, one.Pauses, one.Does));
        Assert.Equal(.25f, one.Into, .001f);
        for (int i = 0; i < 14; i++) one.Step(work, !goes, true, !goes, Smith, Second);
        Assert.Equal((Settles.In, false), (one.Stage, one.Pauses));
        for (int i = 0; i < 3; i++) one.Step(work, !goes, true, !goes, Smith, Second);
        Assert.Equal(goes ? Settles.GetsOut : Settles.In, one.Stage);
        if (!goes) Assert.Equal((true, .5f), (one.Pauses, MathF.Round(one.Into, 3)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhoeverIsLookedAtOnceASecondStopsWhereTheyMayAllTheSame(bool goes)
    {
        Work seldom = new(new(new Piece(Hammers, 1) { Stops = [new(0, .3f), new(.6f, 1)] }), new(3, 3));
        AtWork one = new();
        one.Put(true);
        for (int i = 0; i < 90 && (one.Into is < .49f or > .51f); i++) one.Step(seldom, true, true, false, Smith, Second);
        Assert.Equal(.5f, one.Into, .02f);
        // Every look falls on the middle of the time in which nobody stops, so it is gone on from there to its end.
        one.Step(seldom, !goes, true, !goes, Smith, 1);
        Assert.Equal(goes ? Settles.GetsOut : Settles.In, one.Stage);
        Assert.Equal(!goes, one.Pauses);
        if (!goes) Assert.Equal(.6f, one.Into, .001f);
    }

    [Fact]
    public void NobodyGoesOnWhileTheyAreSpokenToHoweverShortTheirRestIs()
    {
        Work atOnce = Anvil with { Rests = 0 };
        AtWork one = new();
        one.Put(true);
        Go(ref one, atOnce, 5);
        Go(ref one, atOnce, 1.3f, kept: true);
        for (int i = 0; i < 300; i++)
        {
            one.Step(atOnce, true, true, true, Smith, Second);
            Assert.True(one.Pauses);
        }
        one.Step(atOnce, true, true, false, Smith, Second);
        Assert.False(one.Pauses);
    }

    [Fact]
    public void NobodyGoesOnBeforeTheyHaveTurnedBackToTheirWork()
    {
        AtWork one = new();
        one.Put(true);
        Go(ref one, Anvil, 5);
        Go(ref one, Anvil, 2, kept: true);
        Go(ref one, Anvil, 5, ready: false);
        Assert.True(one.Pauses);
        Go(ref one, Anvil, 1.4f);
        Assert.True(one.Pauses);
        Go(ref one, Anvil, .2f);
        Assert.False(one.Pauses);
    }

    [Fact]
    public void WhoeverIsSpokenToWhileTheyGetInDoesNotBeginFirst()
    {
        AtWork one = new();
        Go(ref one, Anvil, .5f);
        for (int i = 0; i < 120; i++)
        {
            one.Step(Anvil, true, true, true, Smith, Second);
            Assert.Equal(one.Stage == Settles.In, one.Pauses);
        }
        Assert.True(one.Pauses);
        Go(ref one, Anvil, 1.6f);
        Assert.Equal((false, Hammers), (one.Pauses, one.Does));
    }

    [Fact]
    public void WhereNobodyStopsComesFromTheMarksOfAMotion()
    {
        // As Studio writes them, with more in it than is wanted here. Two of those that have to be finished lie over each other, and one lies in a time that says something else.
        const string marks = """
            [
              { "phase": "impact", "startSec": 0.6, "endSec": 1.0, "policy": "commit_then_ack", "allowHeadLookAt": true, "occupiedHands": ["L", "R"] },
              { "phase": "ready", "startSec": 0, "endSec": 0.5, "policy": "immediate_exit" },
              { "phase": "rebound", "startSec": 0.9, "endSec": 1.2, "policy": "commit_then_ack" },
              { "phase": "recover", "startSec": 1.2, "endSec": 2, "policy": "abort" },
              { "phase": "sets down", "startSec": 1.6, "endSec": 1.8, "policy": "commit_then_ack" }
            ]
            """;
        InterruptWindow[] windows = JsonSerializer.Deserialize<InterruptWindow[]>(marks, JsonSerializerOptions.Web)!;
        Part[] stops = InterruptWindow.StopsOf(windows, 2)!;
        Assert.Equal([0, .3f, .6f, .8f, .9f, 1], stops.SelectMany(part => new[] { part.From, part.To }), (a, b) => MathF.Abs(a - b) < .0001f);
        // Marks that forbid nothing, and a motion that has to be finished once it is begun.
        Assert.Null(InterruptWindow.StopsOf([windows[1], windows[3]], 2));
        Assert.Null(InterruptWindow.StopsOf([], 2));
        Assert.Empty(InterruptWindow.StopsOf([new(0, 2, InterruptWindow.Finishes)], 2)!);

        Work marked = new(new(new Piece(Hammers, 2) { Stops = stops }));
        for (int moment = 0; moment < 120; moment++)
        {
            AtWork one = new();
            one.Put(true);
            Go(ref one, marked, 3 + moment * Second);
            for (int i = 0; i < 120 && !one.Pauses; i++) one.Step(marked, true, true, true, Smith, Second);
            Assert.True(one.Pauses);
            Assert.DoesNotContain(windows, window => window.Policy == InterruptWindow.Finishes && one.Into * 2 > window.StartSec + .001f && one.Into * 2 < window.EndSec - .001f);
        }
    }

    [Fact]
    public void WhateverThereIsToDoAndHoweverSeldomTheyAreLookedAtTheyStopOnlyWhereTheyMay()
    {
        Random random = new(13341);
        for (int run = 0; run < 5000; run++)
        {
            Piece[] pieces = [.. Enumerable.Range(0, random.Next(1, 4)).Select(does => new Piece(does, .5f + 4 * random.NextSingle(), 1 + random.Next(3), 1, random.Next(1, 4)) { Stops = Some() })];
            Work work = new(new(pieces), new(3, 3));
            AtWork one = new();
            one.Put(true);
            ulong who = (ulong)random.Next(100);
            float each = .01f + 3 * random.NextSingle(), went = 0;
            Go(ref one, work, .1f + 10 * random.NextSingle(), each: .1f, who: who);
            for (; !one.Pauses && went < 40; went += each) one.Step(work, true, true, true, who, each);
            // Every piece has such a moment in each of its rounds, and so nobody goes on for longer than two of the longest.
            Assert.True(one.Pauses && went <= 2 * 4.5f + each, $"Run {run}: after {went:0.0} s they still go on.");
            Part[]? stops = pieces[one.Does].Stops;
            float into = one.Into;
            Assert.True(stops is null || (stops.Length == 0 ? into == 1 : stops.Any(part => into >= part.From && into <= part.To)), $"Run {run}: they stopped at {into:0.000} of {pieces[one.Does]}.");
        }

        Part[]? Some()
        {
            if (random.Next(5) == 0) return null;
            float[] at = [.. Enumerable.Range(0, 2 * random.Next(3)).Select(_ => random.NextSingle()).Order()];
            return [.. at.Chunk(2).Select(two => new Part(two[0], two[1]))];
        }
    }

    [Fact]
    public void AStepMakesNoGarbage()
    {
        AtWork one = new();
        Go(ref one, Anvil, 1);
        Assert.Equal(0, Memory.Least(5, () => { for (int i = 0; i < 20_000; i++) one.Step(Anvil, i % 3000 < 2500, true, i % 700 > 500, Smith, Second); }));
    }
}
