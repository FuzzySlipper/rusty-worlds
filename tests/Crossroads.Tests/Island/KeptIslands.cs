using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Crossroads.Island;

namespace Crossroads.Tests.Island;

/// <summary>
/// Every island that a test plays on, made once by the game's own way and then kept. It takes a second or two to make, and most tests
/// play on the first. That a number always makes the same one, <see cref="IslandTests"/> proves with islands made anew.
/// </summary>
internal static class KeptIslands
{
    private static readonly ConcurrentDictionary<ulong, Lazy<Task<MadeIsland>>> Kept = new();
    private static Func<ulong, Task<MadeIsland>> makes = null!;

    [ModuleInitializer]
    internal static void Keep() => (makes, MadeIsland.From) = (MadeIsland.From, Of);

    internal static IslandLand Land(ulong seed) => Made(seed).Land;
    internal static MadeIsland Made(ulong seed) => Of(seed).GetAwaiter().GetResult();

    private static Task<MadeIsland> Of(ulong seed) => Kept.GetOrAdd(seed, _ => new(() => makes(seed))).Value;
}
