namespace Crossroads.Tests;

/// <summary>Tests that run one at a time, after all that run beside each other, because what they set counts for the whole program.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ByThemselves
{
    public const string Name = "by themselves";
}
