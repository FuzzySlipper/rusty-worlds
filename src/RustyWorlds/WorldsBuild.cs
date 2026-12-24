using System.Reflection;

namespace RustyWorlds;

/// <summary>Which Rusty Worlds a game is running.</summary>
public static class WorldsBuild
{
    /// <summary>
    /// The version of the package the game was built with, such as <c>0.1.7-dev</c>, or <c>0.1.0-source</c> when it was
    /// built from a local checkout.
    /// </summary>
    public static string Version { get; } = Read();

    private static string Read()
    {
        string version = typeof(WorldsBuild).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        int revision = version.IndexOf('+');
        return revision < 0 ? version : version[..revision];
    }
}
