using System.Diagnostics;
using System.Reflection;
using Rusty.Engine;

namespace RustyWorlds.Tests.Roads;

/// <summary>The Engine's own spatial service, which also counts how often it was asked for a way.</summary>
public class Counting : DispatchProxy
{
    private ISpatialService inner = null!;

    internal int Searches { get; private set; }
    internal double Milliseconds { get; private set; }

    internal static (ISpatialService Spatial, Counting Count) Around(ISpatialService inner)
    {
        ISpatialService spatial = Create<ISpatialService, Counting>();
        Counting count = (Counting)(object)spatial;
        count.inner = inner;
        return (spatial, count);
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod!.Name != nameof(ISpatialService.RequestWeightedNavigationPath)) return targetMethod.Invoke(inner, args);
        Searches++;
        long at = Stopwatch.GetTimestamp();
        object? found = targetMethod.Invoke(inner, args);
        Milliseconds += Stopwatch.GetElapsedTime(at).TotalMilliseconds;
        return found;
    }
}
