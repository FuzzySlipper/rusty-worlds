using Rusty.Engine;

namespace RustyWorlds.Presentation;

/// <summary>
/// The facts <c>ui/worlds-notice.ts</c> shows: which Worlds is running, and its sample value. It goes with
/// <see cref="Sample"/> when the first real system arrives.
/// </summary>
public static class SampleNotice
{
    /// <summary>Writes the notice into a game's own projection and returns its index there.</summary>
    public static uint Write(UiValueBuilder values) => values.Object(
        ("version", values.String(WorldsBuild.Version)),
        ("greeting", values.String(Sample.Greeting)));
}
