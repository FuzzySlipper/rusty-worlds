using System.Reflection;
using RustyWorlds;

namespace Crossroads.Tests;

public sealed class WorldsDeliveryTests
{
    [Fact]
    public void Crossroads_runs_the_Worlds_it_was_told_to_use()
    {
        string expected = typeof(WorldsDeliveryTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(fact => fact.Key == "WorldsVersion").Value!;
        Assert.Equal(expected, WorldsBuild.Version);
    }
}
