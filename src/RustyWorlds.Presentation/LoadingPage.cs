using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Loading;

namespace RustyWorlds.Presentation;

/// <summary>
/// The facts that <c>ui/worlds-loading.ts</c> draws of the <see cref="LoadingScreen"/>, and the one thing the player can do there: go on when the
/// screen says that it doesn't get on.
/// <para>The game declares the request in its project: <c>&lt;RustyEngineProductInputIntent Include="worlds.loading"
/// Value="payload:worlds.loading.v1" /&gt;</c>.</para>
/// </summary>
public static class LoadingPage
{
    /// <summary>The request as the project declares it.</summary>
    public static UiIntent Intent { get; } = new("worlds.loading", "worlds.loading.v1");

    /// <summary>Writes the page's facts into the game's own projection and returns their index there, which is null while nothing is loading.</summary>
    /// <param name="values">What is written into.</param>
    /// <param name="screen">The screen.</param>
    /// <param name="key">What the player calls the key that goes on, or nothing.</param>
    public static uint Write(UiValueBuilder values, LoadingScreen screen, string key = "")
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(screen);
        return screen.Facts is not LoadingFacts facts ? values.Null() : values.Object(
            ("title", values.String(facts.Title)),
            ("says", values.String(facts.Says)),
            ("share", facts.Share is double share ? values.Number(share) : values.Null()),
            ("trouble", facts.Trouble is string trouble ? values.String(trouble) : values.Null()),
            ("key", values.String(key)));
    }

    /// <summary>Whether the input is that the player goes on, for <see cref="LoadingScreen.GoOn"/>, which does nothing if the screen has got on meanwhile.</summary>
    public static bool Asks(in ProductInputEvent input)
    {
        if (!Intent.TryRead(input, LoadingJson.Default.LoadingRequest, out LoadingRequest? asked)) return false;
        if (asked.Act != "go-on") throw new JsonException($"The loading screen's page asked for '{asked.Act}'.");
        return true;
    }
}

/// <summary>What the page asks for.</summary>
/// <param name="Act">"go-on".</param>
internal sealed record LoadingRequest(string Act);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LoadingRequest))]
internal sealed partial class LoadingJson : JsonSerializerContext;
