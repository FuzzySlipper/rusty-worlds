using Rusty.Engine;
using RustyWorlds.Loading;

namespace RustyWorlds.Presentation;

/// <summary>The facts that <c>ui/worlds-loading.ts</c> draws of the <see cref="LoadingScreen"/>. The page asks for nothing.</summary>
public static class LoadingPage
{
    /// <summary>Writes the page's facts into the game's own projection and returns their index there, which is null while nothing is loading.</summary>
    public static uint Write(UiValueBuilder values, LoadingScreen screen)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(screen);
        return screen.Facts is not LoadingFacts facts ? values.Null() : values.Object(
            ("title", values.String(facts.Title)),
            ("says", values.String(facts.Says)),
            ("share", facts.Share is double share ? values.Number(share) : values.Null()));
    }
}
