using System.Numerics;
using Crossroads.Bodily;
using Xunit;

namespace Crossroads.Tests.Bodily;

/// <summary>What people who stand together do with their hands and heads, without anybody being drawn.</summary>
public sealed class MannersTests
{
    private const double Second = 1 / 60d;
    private const ulong Host = 11, Guest = 12, Third = 13;

    [Fact]
    public void AWaveGoesOnToItsEndThoughTheOtherWalksOff()
    {
        Manners manners = new();
        double? began = null, ended = null;
        // The guest comes to a place 5 m off, stands there for less long than a wave lasts, and goes away again.
        for (int step = 0; step < 60 * 60 && ended is null; step++)
        {
            double now = step * Second, into = now % 6;
            Vector3 guest = new(0, 0, into < 2 ? -9 + 2 * (float)into : into < 4 ? -5 : -5 - 2 * (float)(into - 4));
            manners.Begin();
            manners.Sees(Host, default, 0, "town", now);
            manners.Sees(Guest, guest, MathF.PI, "town", now);
            Move does = manners.Of(Host, WithPlayer.Nothing, now).Does;
            manners.Of(Guest, WithPlayer.Nothing, now);
            if (does == Move.Wave) began ??= now;
            else if (began is not null) ended = now;
        }
        Assert.NotNull(began);
        Assert.InRange(ended!.Value - began!.Value, 2.1, 2.2);
    }

    [Fact]
    public void TwoSpeakByTurnsAndAThirdOnlyListens()
    {
        Manners manners = new();
        int one = 0, other = 0, both = 0, third = 0;
        for (int step = 0; step < 60 * 120; step++)
        {
            double now = step * Second;
            manners.Begin();
            manners.Sees(Host, default, 0, "town", now);
            manners.Sees(Guest, new(0, 0, -1.5f), MathF.PI, "town", now);
            manners.Sees(Third, new(2, 0, -1), MathF.PI / 2, "town", now);
            bool host = manners.Of(Host, WithPlayer.Nothing, now).Does == Move.Talk, guest = manners.Of(Guest, WithPlayer.Nothing, now).Does == Move.Talk;
            (one, other, both) = (one + (host ? 1 : 0), other + (guest ? 1 : 0), both + (host && guest ? 1 : 0));
            if (manners.Of(Third, WithPlayer.Nothing, now).Does == Move.Talk) third++;
        }
        Assert.True(one > 60 * 20 && other > 60 * 20, $"The one speaks for {one * Second:0} s and the other for {other * Second:0} s.");
        Assert.Equal(0, both);
        Assert.Equal(0, third);
    }

    [Theory, InlineData(true), InlineData(false)]
    public void WhoeverIsWithThePlayerHasEyesForNobodyElse(bool speaks)
    {
        Manners manners = new();
        for (int step = 0; step < 60 * 20; step++)
        {
            double now = step * Second;
            manners.Begin();
            manners.Sees(Host, default, 0, "town", now);
            manners.Sees(Guest, new(0, 0, -1.5f), MathF.PI, "town", now);
            (Move does, float? looks) = manners.Of(Host, speaks ? WithPlayer.Speaks : WithPlayer.Listens, now);
            Assert.Null(looks);
            Assert.True(speaks ? does == Move.Talk : does is Move.Listen or Move.Nod, $"They do {does}.");
        }
    }
}
