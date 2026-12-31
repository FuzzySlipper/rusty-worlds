using System.Reflection;
using Rusty.Engine;

namespace RustyWorlds.Tests.Walking;

/// <summary>The real Engine's spatial service with a note kept of what was asked of it.</summary>
public class Asked : DispatchProxy
{
    private ISpatialService real = null!;

    internal ISpatialService Service { get; private set; } = null!;
    internal List<NavigationStepRequest> Steps { get; } = [];
    internal List<SpatialRaycastRequest> Rays { get; } = [];
    internal List<NavigationGridsRequest> Grids { get; } = [];
    internal List<SoundSolidsRequest> Solids { get; } = [];
    internal int Sweeps { get; private set; }
    internal int Columns { get; private set; }

    internal static Asked Of(ISpatialService real)
    {
        ISpatialService service = Create<ISpatialService, Asked>();
        Asked asked = (Asked)(object)service;
        (asked.Service, asked.real) = (service, real);
        return asked;
    }

    internal void Clear()
    {
        Steps.Clear();
        Rays.Clear();
        Grids.Clear();
        Sweeps = Columns = 0;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? arguments)
    {
        if (arguments is [NavigationStepRequest step, ..]) Steps.Add(step);
        if (arguments is [SpatialRaycastRequest ray, ..]) Rays.Add(ray);
        if (arguments is [NavigationGridsRequest grids, ..]) Grids.Add(grids);
        if (arguments is [SoundSolidsRequest solids, ..]) Solids.Add(solids);
        if (method!.Name == nameof(ISpatialService.CastCapsule)) Sweeps++;
        if (method.Name == nameof(ISpatialService.ExplainCollisionNavigationColumn)) Columns++;
        return method.Invoke(real, arguments);
    }
}
