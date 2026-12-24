using System.Reflection;
using System.Security.Cryptography;
using RustyWorlds;
using RustyWorlds.Playing;

namespace Crossroads.Scenes;

/// <summary>What every script of Crossroads begins with: what it was played on, in a window or without one.</summary>
internal static class Heading
{
    internal static ScriptHeading Now { get; } = new("Crossroads in words", $"Worlds {WorldsBuild.Version}, Engine {Engine}", Build);

    /// <summary>Two builds of the same version differ by this as soon as anything in them does.</summary>
    private static string Build => Convert.ToHexStringLower(SHA256.HashData([.. typeof(Stage).Module.ModuleVersionId.ToByteArray(), .. typeof(Typist).Module.ModuleVersionId.ToByteArray()]))[..8];
    private static string Engine => typeof(Heading).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(one => one.Key == "Engine").Value!;
}
