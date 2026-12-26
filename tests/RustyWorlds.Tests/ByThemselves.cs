namespace RustyWorlds.Tests;

/// <summary>
/// Tests that run one at a time, after all that run beside each other. .NET's count of what a thread has allocated is out while its collector works, so
/// whoever counts every step of a crowd, and whoever makes so much that the collector never rests, have no others beside them.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ByThemselves
{
    public const string Name = "by themselves";
}
