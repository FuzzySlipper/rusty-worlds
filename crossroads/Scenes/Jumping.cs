using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Flying;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Scenes;

/// <summary>What Crossroads says of the scene the player is in, for a developer who jumps about.</summary>
internal sealed class Jumping(Stage stage) : IJumpRules
{
    public (Vector3 Feet, float Yaw, BodySize Body) Player => (stage.Player.Feet, stage.Player.YawDegrees * MathF.PI / 180, stage.Player.Size);
    public Inspector? People => stage.Scene.Inspector;

    public void About(List<Thing> things) => stage.Scene.About(things);
    public string PlaceAt(Vector3 feet) => stage.Scene.PlaceAt(feet);
    public Landing Under(Vector3 eyes, BodySize body) => stage.Scene.Under(eyes, body, stage.Player.Steepest);
    public bool Clear(Vector3 from, Vector3 to) => !stage.Scene.Ground.Barriers.Stops(Reaching.Hand, from, to);
    public string? Stand(Vector3 feet, float yaw) => stage.Jump(feet, yaw);
    // The console it is typed in holds the world while that waits.
    public HourCame PassTo(double hour) => (stage.Scene.Held ?? (stage.Scene.Loads ? "The ground is still loading." : null)) is string why ? HourCame.Refused(why)
        : stage.Play.Unheld(() => stage.Scene.PassTo(hour));
    public IReadOnlyList<string> Weathers => stage.Scene.Weathers;
    public string? Weather => stage.Scene.Weather;
    public string? HaveWeather(string kind) => stage.Scene.HaveWeather(kind);
    public BodySize? BodyOf(ActorId who) => stage.Scene.BodyOf(who);
}
