namespace RustyWorlds.Tests.Places;

internal static class Memory
{
    /// <summary>
    /// The least new memory that any of so many tries used. .NET counts a thread's bytes by the block, and other tests share its
    /// collector, so a single try may show some that nobody used. What a step does use, every try shows.
    /// </summary>
    internal static long Least(int tries, Action once)
    {
        long least = long.MaxValue;
        for (int i = 0; i < tries; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            once();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        return least;
    }
}
