using Xunit;

namespace Crossroads.Tests;

internal static class Memory
{
    /// <summary>
    /// Plays the same thing again, at most five times, until it has used no new memory, and fails with the least that it used if it always does. .NET counts a thread's
    /// bytes by the block of eight thousand, and while other tests make a lot of garbage the rest of a block is now and then counted as used, though nobody did. What the
    /// thing itself uses, every play shows.
    /// </summary>
    /// <param name="play">Plays all of it from the beginning, and gives the bytes that counted.</param>
    internal static void None(Func<long> play)
    {
        long least = long.MaxValue;
        for (int i = 0; i < 5 && least > 0; i++) least = Math.Min(least, play());
        Assert.Equal(0, least);
    }
}
