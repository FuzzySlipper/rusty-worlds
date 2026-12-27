using System.Diagnostics;

namespace Crossroads.Island;

/// <summary>An island before anything of it is in a scene. It is worked out from its number alone and never changes, so several scenes may have the same one.</summary>
/// <param name="Rivers">The picture of its rivers, as a file.</param>
/// <param name="Took">How long it took to make.</param>
internal sealed record MadeIsland(IslandLand Land, IslandCoast Coast, byte[] Rivers, TimeSpan Took)
{
    /// <summary>Where a scene gets its islands: each is made anew, on a thread of its own. Many scenes in one program can keep them instead, as the tests do.</summary>
    internal static Func<ulong, bool, Task<MadeIsland>> From { get; set; } = (seed, trail) => Task.Run(() => Make(seed, trail));

    internal static MadeIsland Make(ulong seed, bool trail = true)
    {
        Stopwatch watch = Stopwatch.StartNew();
        IslandLand land = IslandLand.Make(seed, trail);
        return new(land, new IslandCoast(land), IslandRivers.Picture(land.Map), watch.Elapsed);
    }
}
