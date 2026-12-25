using System.Reflection;
using RustyWorlds.Land;

LandMap map = SmallWorld.Map(SmallWorld.Make(seed: 1, size: 1024), seed: 1);
Console.WriteLine($"RustyWorlds.Land {typeof(LandMap).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion} "
    + $"made land up to {map.Fields.Elevation.Max():F0} m high; the middle stands at {map.At(0, 0).Elevation:F1} m.");
